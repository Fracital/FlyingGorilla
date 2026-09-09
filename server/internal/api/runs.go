package api

import (
	"context"
	"errors"
	"sort"
	"unicode"

	bolt "go.etcd.io/bbolt"
)

func (store *Store) SlotLevel(ctx context.Context, id string, level int) (Player, error) {
	var reply Player
	if level < 1 || level > 1000000 {
		return reply, fault(400, "invalid_request", "Slot level must be 1 to 1000000")
	}
	err := store.update(ctx, func(tx *bolt.Tx) error {
		var record playerRecord
		if err := get(tx, "players", id, &record); err != nil {
			return err
		}
		if level > record.Player.SlotMachineLevel {
			record.Player.SlotMachineLevel = level
		}
		reply = record.Player
		return put(tx, "players", id, record)
	})
	return reply, err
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

func normalizedMode(mode string) string {
	if mode == "level" {
		return ""
	}
	return mode
}

// Faithful to v3.10: statistics are submitted after play; the server keeps the best value.
func (store *Store) SubmitLevel(ctx context.Context, id string, level int) (StatReply, error) {
	var reply StatReply
	if level < 1 || level > 1000000 {
		return reply, fault(400, "invalid_request", "Level must be 1 to 1000000")
	}
	err := store.update(ctx, func(tx *bolt.Tx) error {
		reply = StatReply{}
		var player playerRecord
		if err := get(tx, "players", id, &player); err != nil {
			return err
		}
		previous := player.Player
		if level > player.Player.ClearedLevel {
			player.Player.ClearedLevel = level
			if err := creditChest(&player, &reply); err != nil {
				return err
			}
		}
		reply.Player = player.Player
		return savePlayer(tx, &previous, player)
	})
	if err != nil {
		return StatReply{}, err
	}
	return reply, nil
}

func (store *Store) SubmitEndless(ctx context.Context, id string, score int, key string) (StatReply, error) {
	var reply StatReply
	if score < 0 || score > 2147483647 || !validIdempotency(key) {
		return reply, fault(400, "invalid_request", "Score must be 0 to 2147483647 with a 1 to 128 byte visible ASCII idempotency_key")
	}
	err := store.update(ctx, func(tx *bolt.Tx) error {
		reply = StatReply{}
		var player playerRecord
		if err := get(tx, "players", id, &player); err != nil {
			return err
		}
		receipt := digest(key)
		if previous, exists := player.Endless[receipt]; exists {
			if previous.Score != score {
				return fault(409, "idempotency_conflict", "Submission key was already used with a different score")
			}
			reply = StatReply{Player: player.Player, EarnedChest: previous.EarnedChest}
			return nil
		}
		previous := player.Player
		if score > player.Player.EndlessBest {
			player.Player.EndlessBest = score
		}
		player.HasEndlessScore = true
		if player.ClassScores == nil {
			player.ClassScores = make(map[int]int)
		}
		if best, exists := player.ClassScores[player.Player.PlayerRank]; !exists || score > best {
			player.ClassScores[player.Player.PlayerRank] = score
		}
		if err := creditChest(&player, &reply); err != nil {
			return err
		}
		if player.Endless == nil {
			player.Endless = make(map[string]endlessReceipt)
		}
		player.Endless[receipt] = endlessReceipt{Score: score, EarnedChest: reply.EarnedChest}
		reply.Player = player.Player
		return savePlayer(tx, &previous, player)
	})
	if err != nil {
		return StatReply{}, err
	}
	return reply, nil
}

func creditChest(player *playerRecord, reply *StatReply) error {
	if player.Player.ChestProgress < 0 || player.Player.ChestProgress >= chestCompletionThreshold {
		return errors.New("invalid chest progress")
	}
	player.Player.ChestProgress++
	if player.Player.ChestProgress < chestCompletionThreshold {
		return nil
	}
	chest, err := grantEarnedChest(player)
	if err != nil {
		return err
	}
	player.Player.ChestProgress = 0
	reply.EarnedChest = &chest
	return nil
}

const chestCompletionThreshold = 5

func grantEarnedChest(player *playerRecord) (InventoryItem, error) {
	var chest InventoryItem
	for _, item := range inventorySnapshot(player.Items) {
		if item.ItemID == "chest_0" {
			chest = item
			break
		}
	}
	if chest.InstanceID == "" {
		instance, err := randomID()
		if err != nil {
			return InventoryItem{}, err
		}
		if _, exists := player.Items[instance]; exists {
			return InventoryItem{}, errors.New("inventory instance collision")
		}
		chest = InventoryItem{ItemID: "chest_0", InstanceID: instance}
	}
	if chest.RemainingUses < 0 || chest.RemainingUses >= 2147483647 {
		return InventoryItem{}, fault(409, "inventory_limit", "Chest would exceed inventory limit")
	}
	chest.RemainingUses++
	if player.Items == nil {
		player.Items = make(map[string]InventoryItem)
	}
	player.Items[chest.InstanceID] = chest
	return InventoryItem{ItemID: chest.ItemID, InstanceID: chest.InstanceID, RemainingUses: 1}, nil
}

func (store *Store) Leaderboard(ctx context.Context, limit, offset int, playerID string) ([]Entry, error) {
	entries := make([]Entry, 0)
	err := store.db.View(func(tx *bolt.Tx) error {
		cursor := tx.Bucket([]byte("ranking")).Cursor()
		position := 0
		for key, value := cursor.First(); key != nil; key, value = cursor.Next() {
			if err := ctx.Err(); err != nil {
				return err
			}
			var player playerRecord
			if err := get(tx, "players", string(value), &player); err != nil {
				return err
			}
			if player.Player.ClearedLevel < 1 {
				break
			}
			if (playerID != "" && player.Player.ID == playerID) || (playerID == "" && position >= offset) {
				entries = append(entries, Entry{player.Player.ID, player.Player.DisplayName, player.Player.ClearedLevel, position})
				if playerID != "" || len(entries) >= limit {
					break
				}
			}
			position++
		}
		return nil
	})
	return entries, err
}

func (store *Store) Board(ctx context.Context, mode string, class *int, limit, offset int, playerID string) ([]Entry, error) {
	mode = normalizedMode(mode)
	if (mode != "" && mode != "endless" && mode != "slot") || (class != nil && (mode != "endless" || *class < 0 || *class > 1000)) {
		return nil, fault(400, "invalid_board", "Unknown mode or class")
	}
	if mode == "" {
		return store.Leaderboard(ctx, limit, offset, playerID)
	}
	entries := make([]Entry, 0)
	err := store.db.View(func(tx *bolt.Tx) error {
		return tx.Bucket([]byte("players")).ForEach(func(key, _ []byte) error {
			if err := ctx.Err(); err != nil {
				return err
			}
			var player playerRecord
			if err := get(tx, "players", string(key), &player); err != nil {
				return err
			}
			score, exists := player.Player.EndlessBest, player.HasEndlessScore
			if mode == "slot" {
				score, exists = player.Player.SlotMachineLevel, player.Player.SlotMachineLevel > 0
			}
			if class != nil {
				score, exists = player.ClassScores[*class]
			}
			if exists {
				entries = append(entries, Entry{PlayerID: player.Player.ID, DisplayName: player.Player.DisplayName, Score: score})
			}
			return nil
		})
	})
	if err != nil {
		return nil, err
	}
	sort.Slice(entries, func(left, right int) bool {
		if entries[left].Score != entries[right].Score {
			return entries[left].Score > entries[right].Score
		}
		return entries[left].PlayerID < entries[right].PlayerID
	})
	selected := make([]Entry, 0)
	for position := range entries {
		entries[position].Position = position
		if (playerID != "" && entries[position].PlayerID == playerID) || (playerID == "" && position >= offset && len(selected) < limit) {
			selected = append(selected, entries[position])
		}
	}
	return selected, nil
}
