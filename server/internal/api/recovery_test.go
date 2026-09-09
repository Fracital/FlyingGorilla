package api

import (
	"net/http"
	"testing"

	bolt "go.etcd.io/bbolt"
)

func TestRegistrationRecoveryOnly(t *testing.T) {
	fixture := newFixture(t)
	key := secret(t)
	body := map[string]string{"display_name": "Original", "registration_key": key}
	original := unpack[RegistrationReply](t, call(fixture.handler, "POST", "/v1/players", "", body))
	unpack[MeReply](t, call(fixture.handler, "PATCH", "/v1/me", original.Token, map[string]string{"display_name": "Desired"}))
	recovered := unpack[RegistrationReply](t, call(fixture.handler, "POST", "/v1/players/recover", "", body))
	if recovered.Token != original.Token || recovered.Player.ID != original.Player.ID {
		t.Fatal("recovery changed account identity")
	}
	current := unpack[MeReply](t, call(fixture.handler, "GET", "/v1/me", recovered.Token, nil))
	if current.Player.DisplayName != "Desired" {
		t.Fatal("registration replay overwrote current name")
	}
	expectError(t, call(fixture.handler, "POST", "/v1/players/recover", "", map[string]string{
		"display_name": "Desired", "registration_key": key,
	}), http.StatusConflict, "idempotency_conflict")
	expectError(t, call(fixture.handler, "GET", "/v1/players/recover", "", nil), http.StatusMethodNotAllowed, "method_not_allowed")
	for _, invalid := range []string{
		`{"display_name":"Original"}`,
		`{"display_name":"Original","registration_key":null}`,
		`{"display_name":"Original","registration_key":123}`,
		`{"display_name":"Original","registration_key":"x","extra":true}`,
	} {
		expectError(t, call(fixture.handler, "POST", "/v1/players/recover", "", invalid), http.StatusBadRequest, "invalid_json")
	}

	replacement := newFixture(t)
	expectError(t, call(replacement.handler, "GET", "/v1/me", original.Token, nil), http.StatusUnauthorized, "unauthorized")
	for attempt := 0; attempt < 2; attempt++ {
		expectError(t, call(replacement.handler, "POST", "/v1/players/recover", "", body), http.StatusUnauthorized, "unauthorized")
	}
	if err := replacement.store.db.View(func(transaction *bolt.Tx) error {
		for _, bucket := range []string{"players", "registrations", "tokens"} {
			if transaction.Bucket([]byte(bucket)).Stats().KeyN != 0 {
				t.Errorf("recovery created data in %s", bucket)
			}
		}
		return nil
	}); err != nil {
		t.Fatal(err)
	}
}
