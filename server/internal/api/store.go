package api

import (
	"context"
	"crypto/hmac"
	"crypto/rand"
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"os"
	"path/filepath"
	"strings"
	"time"
	"unicode"

	bolt "go.etcd.io/bbolt"
)

type Store struct {
	db        *bolt.DB
	secret    []byte
	writeGate chan struct{}
	now       func() time.Time
}

func validIdempotency(value string) bool {
	if len(value) < 1 || len(value) > 128 {
		return false
	}
	for _, char := range value {
		if char > unicode.MaxASCII || char < 33 || char > 126 {
			return false
		}
	}
	return true
}

func Open(path string, now func() time.Time) (*Store, error) {
	if now == nil {
		now = time.Now
	}
	if err := os.MkdirAll(filepath.Dir(path), 0700); err != nil {
		return nil, err
	}
	database, err := bolt.Open(path, 0600, &bolt.Options{Timeout: time.Second})
	if err != nil {
		return nil, err
	}
	store := &Store{db: database, writeGate: make(chan struct{}, 1), now: now}
	err = database.Update(func(tx *bolt.Tx) error {
		for _, name := range []string{"meta", "players", "tokens", "registrations", "ranking"} {
			if _, err := tx.CreateBucketIfNotExists([]byte(name)); err != nil {
				return err
			}
		}
		meta := tx.Bucket([]byte("meta"))
		version := meta.Get([]byte("version"))
		if version != nil && string(version) != "1" {
			return errors.New("unsupported database schema")
		}
		if err := meta.Put([]byte("version"), []byte("1")); err != nil {
			return err
		}
		secret := meta.Get([]byte("secret"))
		if secret == nil {
			secret = make([]byte, 32)
			if _, err := rand.Read(secret); err != nil {
				return err
			}
			if err := meta.Put([]byte("secret"), secret); err != nil {
				return err
			}
		}
		if len(secret) != 32 {
			return errors.New("invalid database secret")
		}
		store.secret = append([]byte(nil), secret...)
		return rebuildRanking(tx)
	})
	if err != nil {
		database.Close()
		return nil, err
	}
	return store, nil
}

// Legacy databases indexed ranking by cleared level and cumulative time; reindex on open.
func rebuildRanking(tx *bolt.Tx) error {
	ranking := tx.Bucket([]byte("ranking"))
	var stale [][]byte
	if err := ranking.ForEach(func(key, _ []byte) error {
		stale = append(stale, append([]byte(nil), key...))
		return nil
	}); err != nil {
		return err
	}
	for _, key := range stale {
		if err := ranking.Delete(key); err != nil {
			return err
		}
	}
	return tx.Bucket([]byte("players")).ForEach(func(_, value []byte) error {
		var record playerRecord
		if err := json.Unmarshal(value, &record); err != nil {
			return err
		}
		return ranking.Put([]byte(rankKey(record.Player)), []byte(record.Player.ID))
	})
}

func (store *Store) Close() error { return store.db.Close() }
func (store *Store) Ready() error {
	return store.db.View(func(tx *bolt.Tx) error {
		if tx.Bucket([]byte("players")) == nil {
			return errors.New("missing schema")
		}
		return nil
	})
}

func (store *Store) update(ctx context.Context, action func(*bolt.Tx) error) error {
	select {
	case store.writeGate <- struct{}{}:
	case <-ctx.Done():
		return ctx.Err()
	}
	defer func() { <-store.writeGate }()
	return store.db.Update(func(tx *bolt.Tx) error {
		if err := ctx.Err(); err != nil {
			return err
		}
		if err := action(tx); err != nil {
			return err
		}
		return ctx.Err()
	})
}

func get(tx *bolt.Tx, bucket, key string, target any) error {
	data := tx.Bucket([]byte(bucket)).Get([]byte(key))
	if data == nil {
		return fault(404, "not_found", "Resource not found")
	}
	return json.Unmarshal(data, target)
}
func put(tx *bolt.Tx, bucket, key string, value any) error {
	data, err := json.Marshal(value)
	if err != nil {
		return err
	}
	return tx.Bucket([]byte(bucket)).Put([]byte(key), data)
}
func randomID() (string, error) {
	value := make([]byte, 16)
	if _, err := rand.Read(value); err != nil {
		return "", err
	}
	return hex.EncodeToString(value), nil
}
func digest(value string) string {
	hashed := sha256.Sum256([]byte(value))
	return hex.EncodeToString(hashed[:])
}
func validSecret(value string) bool {
	decoded, err := hex.DecodeString(value)
	return err == nil && len(decoded) == 32 && hex.EncodeToString(decoded) == value
}
func (store *Store) token(key string) string {
	mac := hmac.New(sha256.New, store.secret)
	mac.Write([]byte("fg-api/token/v1:" + key))
	return hex.EncodeToString(mac.Sum(nil))
}
func rankKey(player Player) string {
	return fmt.Sprintf("%07d:%s", 1000000-player.ClearedLevel, player.ID)
}
func savePlayer(tx *bolt.Tx, previous *Player, record playerRecord) error {
	ranking := tx.Bucket([]byte("ranking"))
	if previous != nil {
		if err := ranking.Delete([]byte(rankKey(*previous))); err != nil {
			return err
		}
	}
	if err := ranking.Put([]byte(rankKey(record.Player)), []byte(record.Player.ID)); err != nil {
		return err
	}
	return put(tx, "players", record.Player.ID, record)
}

func (store *Store) Register(ctx context.Context, name, key string) (RegistrationReply, error) {
	return store.register(ctx, name, key, false)
}

func (store *Store) register(ctx context.Context, name, key string, recoveryOnly bool) (RegistrationReply, error) {
	var reply RegistrationReply
	key = strings.ToLower(key)
	name, err := normalizeName(name)
	if err != nil {
		return reply, fault(400, "invalid_display_name", err.Error())
	}
	if !validSecret(key) {
		return reply, fault(400, "invalid_registration_key", "registration_key must be 32 random bytes encoded as 64 hex characters")
	}
	err = store.update(ctx, func(tx *bolt.Tx) error {
		var registration registrationRecord
		if tx.Bucket([]byte("registrations")).Get([]byte(digest(key))) != nil {
			if err := get(tx, "registrations", digest(key), &registration); err != nil {
				return err
			}
			if registration.Name != name {
				return fault(409, "idempotency_conflict", "Registration key was already used with a different display_name")
			}
			reply = RegistrationReply{store.token(key), registration.Player}
			return nil
		}
		if recoveryOnly {
			return fault(401, "unauthorized", "Original registration unavailable; restore the original database")
		}
		id, err := randomID()
		if err != nil {
			return err
		}
		player := Player{ID: id, DisplayName: name}
		token := store.token(key)
		if err := savePlayer(tx, nil, playerRecord{Player: player}); err != nil {
			return err
		}
		if err := put(tx, "registrations", digest(key), registrationRecord{name, player}); err != nil {
			return err
		}
		if err := tx.Bucket([]byte("tokens")).Put([]byte(digest(token)), []byte(id)); err != nil {
			return err
		}
		reply = RegistrationReply{token, player}
		return nil
	})
	return reply, err
}

func (store *Store) Authenticate(ctx context.Context, token string) (string, error) {
	if !validSecret(token) {
		return "", fault(401, "unauthorized", "Valid bearer token required")
	}
	var id string
	err := store.db.View(func(tx *bolt.Tx) error {
		if err := ctx.Err(); err != nil {
			return err
		}
		id = string(tx.Bucket([]byte("tokens")).Get([]byte(digest(token))))
		if id == "" {
			return fault(401, "unauthorized", "Valid bearer token required")
		}
		return nil
	})
	return id, err
}

func (store *Store) Me(ctx context.Context, id string) (MeReply, error) {
	var reply MeReply
	err := store.db.View(func(tx *bolt.Tx) error {
		if err := ctx.Err(); err != nil {
			return err
		}
		var player playerRecord
		if err := get(tx, "players", id, &player); err != nil {
			return err
		}
		reply.Player = player.Player
		return nil
	})
	return reply, err
}

func (store *Store) Rename(ctx context.Context, id, name string) (Player, error) {
	var reply Player
	name, err := normalizeName(name)
	if err != nil {
		return reply, fault(400, "invalid_display_name", err.Error())
	}
	err = store.update(ctx, func(tx *bolt.Tx) error {
		var player playerRecord
		if err := get(tx, "players", id, &player); err != nil {
			return err
		}
		previous := player.Player
		player.Player.DisplayName = name
		reply = player.Player
		return savePlayer(tx, &previous, player)
	})
	return reply, err
}
