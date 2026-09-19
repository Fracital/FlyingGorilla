package api

import (
	"context"
	"encoding/json"
	"fmt"
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"
	"time"

	"github.com/coder/websocket"
)

func dialSocket(t *testing.T, handler http.Handler, origin string) (*websocket.Conn, *http.Response) {
	t.Helper()
	server := httptest.NewServer(handler)
	t.Cleanup(server.Close)
	header := http.Header{}
	if origin != "" {
		header.Set("Origin", origin)
	}
	ctx, cancel := context.WithTimeout(context.Background(), 2*time.Second)
	t.Cleanup(cancel)
	connection, response, err := websocket.Dial(ctx, "ws"+strings.TrimPrefix(server.URL, "http")+"/socket", &websocket.DialOptions{
		HTTPHeader:   header,
		Subprotocols: []string{socketSubprotocol},
	})
	if err != nil {
		t.Fatalf("dial socket: %v", err)
	}
	t.Cleanup(func() { _ = connection.Close(websocket.StatusNormalClosure, "test complete") })
	return connection, response
}

func sendCommand(t *testing.T, connection *websocket.Conn, payload string) socketReply {
	t.Helper()
	ctx, cancel := context.WithTimeout(context.Background(), 2*time.Second)
	defer cancel()
	if err := connection.Write(ctx, websocket.MessageText, []byte(payload)); err != nil {
		t.Fatalf("write command: %v", err)
	}
	messageType, data, err := connection.Read(ctx)
	if err != nil {
		t.Fatalf("read reply: %v", err)
	}
	if messageType != websocket.MessageText {
		t.Fatalf("reply type = %v, want text", messageType)
	}
	var reply socketReply
	if err := json.Unmarshal(data, &reply); err != nil {
		t.Fatalf("decode reply: %v", err)
	}
	return reply
}

func productionHandler(fixture *fixture) http.Handler {
	return NewHandler(fixture.store, HTTPConfig{RatePerMinute: 100000})
}

func TestSocketHelloAndCommandCorrelation(t *testing.T) {
	fixture := newFixture(t)
	connection, response := dialSocket(t, productionHandler(fixture), "")
	if response.StatusCode != http.StatusSwitchingProtocols || connection.Subprotocol() != socketSubprotocol {
		t.Fatalf("handshake = %d %q", response.StatusCode, connection.Subprotocol())
	}
	reply := sendCommand(t, connection, `{"v":1,"id":"hello-1","op":"hello","body":{}}`)
	if !reply.OK || reply.ID != "hello-1" || reply.Version != socketVersion || reply.Error != nil {
		t.Fatalf("unexpected hello reply: %+v", reply)
	}
}

func TestSocketRejectsCrossOriginHandshake(t *testing.T) {
	fixture := newFixture(t)
	server := httptest.NewServer(productionHandler(fixture))
	defer server.Close()
	ctx, cancel := context.WithTimeout(context.Background(), 2*time.Second)
	defer cancel()
	_, response, err := websocket.Dial(ctx, "ws"+strings.TrimPrefix(server.URL, "http")+"/socket", &websocket.DialOptions{
		HTTPHeader:   http.Header{"Origin": []string{"https://evil.example"}},
		Subprotocols: []string{socketSubprotocol},
	})
	if err == nil || response == nil || response.StatusCode != http.StatusForbidden {
		t.Fatalf("cross-origin dial err=%v status=%v", err, response)
	}
}

func TestSocketProtocolErrorsRemainCorrelated(t *testing.T) {
	fixture := newFixture(t)
	connection, _ := dialSocket(t, productionHandler(fixture), "")
	tests := []struct {
		name    string
		payload string
		id      string
		code    string
	}{
		{"unsupported version", `{"v":2,"id":"version-1","op":"hello"}`, "version-1", "unsupported_version"},
		{"unknown operation", `{"v":1,"id":"unknown-1","op":"account.nope"}`, "unknown-1", "unknown_operation"},
		{"unknown field", `{"v":1,"id":"strict-1","op":"hello","extra":true}`, "strict-1", "invalid_envelope"},
		{"malformed json", `{"v":1`, "", "invalid_envelope"},
	}
	for _, test := range tests {
		t.Run(test.name, func(t *testing.T) {
			reply := sendCommand(t, connection, test.payload)
			if reply.OK || reply.ID != test.id || reply.Error == nil || reply.Error.Code != test.code {
				t.Fatalf("reply = %+v", reply)
			}
		})
	}
}

func TestSocketRejectsMissingSubprotocol(t *testing.T) {
	fixture := newFixture(t)
	server := httptest.NewServer(productionHandler(fixture))
	defer server.Close()
	ctx, cancel := context.WithTimeout(context.Background(), 2*time.Second)
	defer cancel()
	connection, _, err := websocket.Dial(ctx, "ws"+strings.TrimPrefix(server.URL, "http")+"/socket", nil)
	if err != nil {
		t.Fatalf("dial: %v", err)
	}
	defer connection.CloseNow()
	_, _, err = connection.Read(ctx)
	if websocket.CloseStatus(err) != websocket.StatusPolicyViolation {
		t.Fatalf("close status = %v, want policy violation; err=%v", websocket.CloseStatus(err), err)
	}
}

func TestSocketRejectsOversizedMessage(t *testing.T) {
	gateway := newSocketGateway(&API{}, socketConfig{MaxMessageBytes: 128})
	connection, _ := dialSocket(t, gateway, "")
	ctx, cancel := context.WithTimeout(context.Background(), 2*time.Second)
	defer cancel()
	payload := `{"v":1,"id":"large-1","op":"hello","body":{"padding":"` + strings.Repeat("x", 128) + `"}}`
	if err := connection.Write(ctx, websocket.MessageText, []byte(payload)); err != nil {
		t.Fatalf("write oversized message: %v", err)
	}
	_, _, err := connection.Read(ctx)
	if websocket.CloseStatus(err) != websocket.StatusMessageTooBig {
		t.Fatalf("close status = %v, want message too big; err=%v", websocket.CloseStatus(err), err)
	}
}

func TestSocketIsOnlyProductTransport(t *testing.T) {
	fixture := newFixture(t)
	for _, path := range []string{"/v1/config", "/v1/me", "/v2/me", "/v2/runs/start"} {
		response := call(productionHandler(fixture), http.MethodGet, path, "", nil)
		if response.Code != http.StatusNotFound {
			t.Fatalf("%s returned %d, want 404", path, response.Code)
		}
	}
	for _, path := range []string{"/healthz", "/readyz"} {
		response := call(productionHandler(fixture), http.MethodGet, path, "", nil)
		if response.Code != http.StatusOK {
			t.Fatalf("%s returned %d", path, response.Code)
		}
	}
}

func TestSocketPublicProductCommands(t *testing.T) {
	fixture := newFixture(t)
	connection, _ := dialSocket(t, productionHandler(fixture), "")
	for _, test := range []struct {
		id string
		op string
	}{
		{"config-1", "config.get"},
		{"title-1", "title.get"},
	} {
		reply := sendCommand(t, connection, fmt.Sprintf(`{"v":1,"id":%q,"op":%q,"body":{}}`, test.id, test.op))
		if !reply.OK || reply.ID != test.id {
			t.Fatalf("%s reply = %+v", test.op, reply)
		}
	}
}

func TestSocketAccountSwitchReleasesPreviousPlayLock(t *testing.T) {
	gateway := newSocketGateway(nil, socketConfig{})
	peer := &socketPeer{id: "connection-1", accountID: "account-old", replies: make(chan socketReply, 1)}
	gateway.peers[peer.id] = peer
	gateway.playing["account-old"] = peer.id

	previous, released := gateway.setPeerAccount(peer, "account-new")
	if previous != "account-old" || !released {
		t.Fatalf("switch result = previous %q released %v", previous, released)
	}
	if peer.accountID != "account-new" {
		t.Fatalf("peer account = %q, want account-new", peer.accountID)
	}
	if holder := gateway.playLockHolder("account-old"); holder != "" {
		t.Fatalf("previous account lock remains held by %q", holder)
	}
	if holder := gateway.playLockHolder("account-new"); holder != "" {
		t.Fatalf("switch unexpectedly acquired new account lock for %q", holder)
	}
}

func TestSocketSameAccountRebindKeepsPlayLock(t *testing.T) {
	gateway := newSocketGateway(nil, socketConfig{})
	peer := &socketPeer{id: "connection-1", accountID: "account-1", replies: make(chan socketReply, 1)}
	gateway.peers[peer.id] = peer
	gateway.playing["account-1"] = peer.id

	previous, released := gateway.setPeerAccount(peer, "account-1")
	if previous != "account-1" || released {
		t.Fatalf("rebind result = previous %q released %v", previous, released)
	}
	if holder := gateway.playLockHolder("account-1"); holder != peer.id {
		t.Fatalf("same-account rebind lost play lock: holder %q", holder)
	}
}

func TestSocketStateChangedOnlyReachesSiblingDevices(t *testing.T) {
	gateway := newSocketGateway(nil, socketConfig{})
	source := &socketPeer{id: "source", accountID: "account-1", replies: make(chan socketReply, 1)}
	sibling := &socketPeer{id: "sibling", accountID: "account-1", replies: make(chan socketReply, 1)}
	unrelated := &socketPeer{id: "unrelated", accountID: "account-2", replies: make(chan socketReply, 1)}
	gateway.peers[source.id] = source
	gateway.peers[sibling.id] = sibling
	gateway.peers[unrelated.id] = unrelated

	gateway.broadcastStateChanged("account-1", source.id, "slot.spin")
	event := <-sibling.replies
	if event.Event != "state.changed" {
		t.Fatalf("sibling event = %+v", event)
	}
	body, ok := event.Body.(map[string]any)
	if !ok || body["reason"] != "slot.spin" {
		t.Fatalf("sibling body = %#v", event.Body)
	}
	if len(source.replies) != 0 || len(unrelated.replies) != 0 {
		t.Fatal("state event leaked to the source or an unrelated account")
	}
}

func TestSocketAccountStateMutationClassification(t *testing.T) {
	for _, operation := range []string{
		"account.update", "account.delete", "account.username", "account.claim", "account.password",
		"account.passkey.finish", "account.passkey.rename", "account.passkey.delete",
		"account.session.revoke", "account.link_device", "auth.logout", "auth.logout_all",
		"slot.spin", "run.bananas", "wallet.consume", "inventory.consume", "gatcha.draw",
	} {
		if !changesAccountState(socketCommand{Op: operation}) {
			t.Fatalf("%s should invalidate sibling account state", operation)
		}
	}
	if changesAccountState(socketCommand{Op: "wallet.get"}) {
		t.Fatal("wallet.get must not invalidate sibling account state")
	}
	if changesAccountState(socketCommand{Op: "run.segment", Body: json.RawMessage(`{"final":false}`)}) {
		t.Fatal("non-final run segment must not invalidate sibling account state")
	}
	if !changesAccountState(socketCommand{Op: "run.segment", Body: json.RawMessage(`{"final":true}`)}) {
		t.Fatal("final run segment should invalidate sibling account state")
	}
}
