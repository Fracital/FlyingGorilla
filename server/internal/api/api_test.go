package api

import (
	"bytes"
	"crypto/rand"
	"encoding/hex"
	"encoding/json"
	"net/http"
	"net/http/httptest"
	"net/netip"
	"os"
	"path/filepath"
	"reflect"
	"strings"
	"sync"
	"testing"
	"time"
)

type fakeClock struct {
	mutex   sync.Mutex
	current time.Time
}

func (clock *fakeClock) Now() time.Time {
	clock.mutex.Lock()
	defer clock.mutex.Unlock()
	return clock.current
}
func (clock *fakeClock) Add(duration time.Duration) {
	clock.mutex.Lock()
	defer clock.mutex.Unlock()
	clock.current = clock.current.Add(duration)
}

type fixture struct {
	store   *Store
	handler http.Handler
	clock   *fakeClock
	path    string
}

func newFixture(t *testing.T) *fixture {
	t.Helper()
	fixture := &fixture{clock: &fakeClock{current: time.Date(2026, 9, 8, 12, 0, 0, 0, time.UTC)}, path: filepath.Join(t.TempDir(), "state.db")}
	fixture.open(t)
	t.Cleanup(func() {
		if fixture.store != nil {
			fixture.store.Close()
		}
	})
	return fixture
}
func (fixture *fixture) open(t *testing.T) {
	t.Helper()
	var err error
	fixture.store, err = Open(fixture.path, fixture.clock.Now)
	if err != nil {
		t.Fatal(err)
	}
	fixture.handler = newHTTPTestHandler(fixture.store, HTTPConfig{RatePerMinute: 100000})
}
func secret(t *testing.T) string {
	t.Helper()
	data := make([]byte, 32)
	if _, err := rand.Read(data); err != nil {
		t.Fatal(err)
	}
	return hex.EncodeToString(data)
}
func call(handler http.Handler, method, path, token string, body any) *httptest.ResponseRecorder {
	var encoded []byte
	if raw, ok := body.(string); ok {
		encoded = []byte(raw)
	} else if body != nil {
		encoded, _ = json.Marshal(body)
	}
	request := httptest.NewRequest(method, path, bytes.NewReader(encoded))
	request.Header.Set("Content-Type", "application/json")
	if token != "" {
		request.Header.Set("Authorization", "Bearer "+token)
	}
	response := httptest.NewRecorder()
	handler.ServeHTTP(response, request)
	return response
}
func unpack[T any](t *testing.T, response *httptest.ResponseRecorder) T {
	t.Helper()
	if response.Code != 200 {
		t.Fatalf("HTTP %d: %s", response.Code, response.Body)
	}
	var value T
	if err := json.Unmarshal(response.Body.Bytes(), &value); err != nil {
		t.Fatal(err)
	}
	return value
}
func expectError(t *testing.T, response *httptest.ResponseRecorder, status int, code string) {
	t.Helper()
	var body struct {
		Error struct {
			Code    string `json:"code"`
			Message string `json:"message"`
		} `json:"error"`
	}
	if err := json.Unmarshal(response.Body.Bytes(), &body); err != nil {
		t.Fatal(err)
	}
	if response.Code != status || body.Error.Code != code || body.Error.Message == "" {
		t.Fatalf("wanted %d %s, got %d %s", status, code, response.Code, response.Body)
	}
}
func (fixture *fixture) register(t *testing.T, name string) RegistrationReply {
	t.Helper()
	return unpack[RegistrationReply](t, call(fixture.handler, "POST", "/v1/players", "", map[string]string{"display_name": name, "registration_key": secret(t)}))
}
func (fixture *fixture) me(t *testing.T, token string) MeReply {
	t.Helper()
	return unpack[MeReply](t, call(fixture.handler, "GET", "/v1/me", token, nil))
}

func TestPersistenceRegistrationAndCredentialSeparation(t *testing.T) {
	fixture := newFixture(t)
	key := secret(t)
	body := map[string]string{"display_name": "Player", "registration_key": key}
	registered := unpack[RegistrationReply](t, call(fixture.handler, "POST", "/v1/players", "", body))
	if registered.Player.ID == registered.Player.DisplayName || registered.Token == key || !validSecret(registered.Token) {
		t.Fatal("invalid credential separation")
	}
	unpack[map[string]Player](t, call(fixture.handler, "PATCH", "/v1/me", registered.Token, map[string]string{"display_name": "Renamed"}))
	if err := fixture.store.Close(); err != nil {
		t.Fatal(err)
	}
	fixture.store = nil
	data, err := os.ReadFile(fixture.path)
	if err != nil {
		t.Fatal(err)
	}
	if bytes.Contains(data, []byte(key)) || bytes.Contains(data, []byte(registered.Token)) {
		t.Fatal("raw credential persisted")
	}
	fixture.open(t)
	if retry := call(fixture.handler, "POST", "/v1/players", "", body); !reflect.DeepEqual(unpack[RegistrationReply](t, retry), registered) {
		t.Fatal("registration retry changed")
	}
	me := fixture.me(t, registered.Token)
	if me.Player.DisplayName != "Renamed" || me.Player.ClearedLevel != 0 {
		t.Fatal(me)
	}
	body["display_name"] = "Different"
	expectError(t, call(fixture.handler, "POST", "/v1/players", "", body), 409, "idempotency_conflict")
}

func TestStrictJSONAndHTTPFailures(t *testing.T) {
	fixture := newFixture(t)
	player := fixture.register(t, "Player")
	for _, body := range []string{`null`, `[]`, `{}`, `{"display_name":null}`, `{"display_name":"a","display_name":"b"}`, `{"Display_Name":"a"}`, `{"display_name":"a","unknown":1}`, `{"display_name":2}`, `{"display_name":"a"} {}`, `{"display_name":"a"} trailing`} {
		expectError(t, call(fixture.handler, "PATCH", "/v1/me", player.Token, body), 400, "invalid_json")
	}
	expectError(t, call(fixture.handler, "PATCH", "/v1/me", player.Token, map[string]string{"display_name": strings.Repeat("a", 5000)}), 413, "body_too_large")
	expectError(t, call(fixture.handler, "PATCH", "/v1/me", player.Token, map[string]string{"display_name": "<color=red>x"}), 400, "invalid_display_name")
	expectError(t, call(fixture.handler, "GET", "/v1/me", "", nil), 401, "unauthorized")
	expectError(t, call(fixture.handler, "GET", "/v1/me", secret(t), nil), 401, "unauthorized")
	expectError(t, call(fixture.handler, "POST", "/v1/players", "", map[string]string{"display_name": "Name", "registration_key": "weak"}), 400, "invalid_registration_key")
	for _, path := range []string{"/v1/stats/level", "/v1/stats/endless", "/v1/stats/slot", "/v1/leaderboard", "/v1/leaderboard/me", "/v1/leaderboard/status"} {
		expectError(t, call(fixture.handler, "GET", path, "", nil), 404, "not_found")
	}
	request := httptest.NewRequest("PATCH", "/v1/me", strings.NewReader(`{"display_name":"a"}`))
	request.Header.Set("Authorization", "Bearer "+player.Token)
	response := httptest.NewRecorder()
	fixture.handler.ServeHTTP(response, request)
	expectError(t, response, 415, "unsupported_media_type")
	expectError(t, call(fixture.handler, "DELETE", "/v1/me", player.Token, nil), 405, "method_not_allowed")
	expectError(t, call(fixture.handler, "GET", "/missing", "", nil), 404, "not_found")
	expectError(t, call(fixture.handler, "POST", "/v1/runs/start", player.Token, "{}"), 404, "not_found")
	for _, path := range []string{"/healthz", "/readyz"} {
		unpack[map[string]string](t, call(fixture.handler, "GET", path, "", nil))
	}
}

func TestRateBoundProxyAndTimeoutRollback(t *testing.T) {
	limits := newLimiter(2, 2)
	now := time.Now()
	if !limits.allow("one", now) || !limits.allow("one", now) || limits.allow("one", now) || !limits.allow("two", now) || limits.allow("three", now) || len(limits.windows) != 2 {
		t.Fatal("rate or capacity bound broken")
	}
	if !limits.allow("three", now.Add(time.Minute)) || len(limits.windows) != 1 {
		t.Fatal("expired state not reclaimed")
	}
	request := httptest.NewRequest("GET", "/", nil)
	request.RemoteAddr = "192.0.2.1:3000"
	request.Header.Set("X-Real-IP", "198.51.100.1")
	trusted := netip.MustParsePrefix("127.0.0.1/32")
	if clientIP(request, trusted) != "192.0.2.1" {
		t.Fatal("trusted spoofed forwarded address")
	}
	request.RemoteAddr = "127.0.0.1:3000"
	if clientIP(request, trusted) != "198.51.100.1" {
		t.Fatal("proxy address ignored")
	}
	fixture := newFixture(t)
	player := fixture.register(t, "Player")
	handler := newHTTPTestHandler(fixture.store, HTTPConfig{RatePerMinute: 1})
	unpack[MeReply](t, call(handler, "GET", "/v1/me", player.Token, nil))
	expectError(t, call(handler, "GET", "/v1/me", player.Token, nil), 429, "rate_limited")
	handler = newHTTPTestHandler(fixture.store, HTTPConfig{RequestTimeout: 10 * time.Millisecond})
	fixture.store.writeGate <- struct{}{}
	response := call(handler, "PATCH", "/v1/me", player.Token, map[string]string{"display_name": "Blocked"})
	<-fixture.store.writeGate
	expectError(t, response, 503, "request_timeout")
	if fixture.me(t, player.Token).Player.DisplayName != "Player" {
		t.Fatal("timed out transaction committed")
	}
	fixture.store.Close()
	fixture.store = nil
	expectError(t, call(fixture.handler, "GET", "/readyz", "", nil), 503, "unavailable")
}
