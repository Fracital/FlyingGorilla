package api

import (
	"bytes"
	"context"
	"encoding/binary"
	"encoding/json"
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"
	"time"

	"github.com/coder/websocket"
)

func TestSocketBinaryGatewayHello(t *testing.T) {
	fixture := newFixture(t)
	server := httptest.NewServer(productionHandler(fixture))
	defer server.Close()
	ctx, cancel := context.WithTimeout(context.Background(), 2*time.Second)
	defer cancel()
	connection, response, err := websocket.Dial(ctx, "ws"+strings.TrimPrefix(server.URL, "http")+"/socket", &websocket.DialOptions{
		Subprotocols: []string{socketSubprotocolV2},
	})
	if err != nil {
		t.Fatalf("dial: %v", err)
	}
	defer connection.CloseNow()
	if response.StatusCode != http.StatusSwitchingProtocols || connection.Subprotocol() != socketSubprotocolV2 {
		t.Fatalf("handshake = %d %q", response.StatusCode, connection.Subprotocol())
	}

	frame, err := encodeSocketBinaryFrame(socketBinaryCommand, 7, []byte(`{"op":"hello","body":{}}`), defaultSocketMaxBytes)
	if err != nil {
		t.Fatal(err)
	}
	if err := connection.Write(ctx, websocket.MessageBinary, frame); err != nil {
		t.Fatalf("write: %v", err)
	}
	messageType, replyFrame, err := connection.Read(ctx)
	if err != nil {
		t.Fatalf("read: %v", err)
	}
	if messageType != websocket.MessageBinary {
		t.Fatalf("message type = %v, want binary", messageType)
	}
	sequence, kind, payload, problem := decodeSocketBinaryFrame(replyFrame, defaultSocketMaxBytes)
	if problem != nil {
		t.Fatalf("decode: %+v", problem)
	}
	if sequence != 7 || kind != socketBinaryReply {
		t.Fatalf("reply header = sequence %d kind %d", sequence, kind)
	}
	var reply socketBinaryReplyPayload
	if err := json.Unmarshal(payload, &reply); err != nil {
		t.Fatal(err)
	}
	var hello struct {
		Version     int    `json:"version"`
		Subprotocol string `json:"subprotocol"`
	}
	if err := json.Unmarshal(reply.Body, &hello); err != nil {
		t.Fatal(err)
	}
	if !reply.OK || hello.Version != int(socketBinaryVersion) || hello.Subprotocol != socketSubprotocolV2 {
		t.Fatalf("hello = reply %+v body %+v", reply, hello)
	}
}

func TestSocketBinaryCommandRoundTrip(t *testing.T) {
	payload := []byte(`{"op":"run.segment","body":{"index":4},"auth":"token"}`)
	frame, err := encodeSocketBinaryFrame(socketBinaryCommand, 17, payload, defaultSocketMaxBytes)
	if err != nil {
		t.Fatal(err)
	}
	command, problem := decodeSocketBinaryCommand(frame, defaultSocketMaxBytes)
	if problem != nil {
		t.Fatalf("decode: %+v", problem)
	}
	if command.Version != socketVersion || command.ID != "17" || command.Op != "run.segment" || command.Auth != "token" || string(command.Body) != `{"index":4}` {
		t.Fatalf("command = %+v", command)
	}
}

func TestSocketBinaryReplyRoundTrip(t *testing.T) {
	frame, err := encodeSocketBinaryReply(successReply("29", map[string]any{"next_index": 3}), defaultSocketMaxBytes)
	if err != nil {
		t.Fatal(err)
	}
	sequence, kind, payload, problem := decodeSocketBinaryFrame(frame, defaultSocketMaxBytes)
	if problem != nil {
		t.Fatalf("decode: %+v", problem)
	}
	if sequence != 29 || kind != socketBinaryReply {
		t.Fatalf("header = sequence %d kind %d", sequence, kind)
	}
	var reply socketBinaryReplyPayload
	if err := json.Unmarshal(payload, &reply); err != nil {
		t.Fatal(err)
	}
	if !reply.OK || string(reply.Body) != `{"next_index":3}` {
		t.Fatalf("reply = %+v", reply)
	}
}

func TestSocketBinaryEventRoundTrip(t *testing.T) {
	frame, err := encodeSocketBinaryReply(socketReply{Version: socketVersion, Event: "run.presence", Body: map[string]any{"active": true}}, defaultSocketMaxBytes)
	if err != nil {
		t.Fatal(err)
	}
	sequence, kind, payload, problem := decodeSocketBinaryFrame(frame, defaultSocketMaxBytes)
	if problem != nil {
		t.Fatalf("decode: %+v", problem)
	}
	if sequence != 0 || kind != socketBinaryEvent {
		t.Fatalf("header = sequence %d kind %d", sequence, kind)
	}
	var event socketBinaryReplyPayload
	if err := json.Unmarshal(payload, &event); err != nil {
		t.Fatal(err)
	}
	if event.Event != "run.presence" || string(event.Body) != `{"active":true}` {
		t.Fatalf("event = %+v", event)
	}
}

func TestSocketBinaryStateChangedEventRoundTrip(t *testing.T) {
	frame, err := encodeSocketBinaryReply(socketReply{Version: socketVersion, Event: "state.changed", Body: map[string]any{"reason": "slot.spin"}}, defaultSocketMaxBytes)
	if err != nil {
		t.Fatal(err)
	}
	sequence, kind, payload, problem := decodeSocketBinaryFrame(frame, defaultSocketMaxBytes)
	if problem != nil {
		t.Fatalf("decode: %+v", problem)
	}
	if sequence != 0 || kind != socketBinaryEvent {
		t.Fatalf("header = sequence %d kind %d", sequence, kind)
	}
	var event socketBinaryReplyPayload
	if err := json.Unmarshal(payload, &event); err != nil {
		t.Fatal(err)
	}
	if event.Event != "state.changed" || string(event.Body) != `{"reason":"slot.spin"}` {
		t.Fatalf("event = %+v", event)
	}
}

func TestSocketBinaryRejectsMalformedFrames(t *testing.T) {
	valid, err := encodeSocketBinaryFrame(socketBinaryCommand, 1, []byte(`{"op":"hello"}`), defaultSocketMaxBytes)
	if err != nil {
		t.Fatal(err)
	}
	tests := []struct {
		name  string
		frame []byte
	}{
		{name: "short", frame: valid[:socketBinaryHeader-1]},
		{name: "magic", frame: mutateBinaryFrame(valid, 0, 0)},
		{name: "version", frame: mutateBinaryFrame(valid, 2, 99)},
		{name: "flags", frame: mutateBinaryFrame(valid, 4, 1)},
		{name: "reserved", frame: mutateBinaryFrame(valid, 5, 1)},
		{name: "length", frame: mutateBinaryLength(valid, 999)},
		{name: "trailing", frame: append(append([]byte(nil), valid...), 0)},
	}
	for _, test := range tests {
		t.Run(test.name, func(t *testing.T) {
			if _, _, _, problem := decodeSocketBinaryFrame(test.frame, defaultSocketMaxBytes); problem == nil {
				t.Fatal("malformed frame was accepted")
			}
		})
	}
}

func TestSocketBinaryRejectsInvalidCommands(t *testing.T) {
	tests := []struct {
		name     string
		sequence uint32
		payload  string
	}{
		{name: "zero sequence", sequence: 0, payload: `{"op":"hello"}`},
		{name: "missing operation", sequence: 1, payload: `{}`},
		{name: "unknown field", sequence: 1, payload: `{"op":"hello","extra":true}`},
		{name: "multiple payloads", sequence: 1, payload: `{"op":"hello"}{}`},
	}
	for _, test := range tests {
		t.Run(test.name, func(t *testing.T) {
			frame, err := encodeSocketBinaryFrame(socketBinaryCommand, test.sequence, []byte(test.payload), defaultSocketMaxBytes)
			if err != nil {
				t.Fatal(err)
			}
			if _, problem := decodeSocketBinaryCommand(frame, defaultSocketMaxBytes); problem == nil {
				t.Fatal("invalid command was accepted")
			}
		})
	}
}

func FuzzSocketBinaryFrame(f *testing.F) {
	for _, seed := range []struct {
		kind     byte
		sequence uint32
		payload  string
	}{
		{socketBinaryCommand, 1, `{"op":"hello","body":{}}`},
		{socketBinaryReply, 7, `{"ok":true,"body":{}}`},
		{socketBinaryEvent, 0, `{"event":"run.presence","body":{"active":true}}`},
	} {
		frame, err := encodeFrameForFuzz(seed.kind, seed.sequence, []byte(seed.payload))
		if err != nil {
			f.Fatal(err)
		}
		f.Add(frame)
	}
	f.Add([]byte{})

	f.Fuzz(func(t *testing.T, frame []byte) {
		sequence, kind, payload, problem := decodeSocketBinaryFrame(frame, defaultSocketMaxBytes)
		if problem != nil {
			return
		}
		canonical, err := encodeFrameForFuzz(kind, sequence, payload)
		if err != nil {
			t.Fatalf("re-encode accepted frame: %v", err)
		}
		if !bytes.Equal(canonical, frame) {
			t.Fatalf("accepted noncanonical frame: %x; canonical: %x", frame, canonical)
		}
		if kind == socketBinaryCommand {
			_, _ = decodeSocketBinaryCommand(frame, defaultSocketMaxBytes)
		}
	})
}

func encodeFrameForFuzz(kind byte, sequence uint32, payload []byte) ([]byte, error) {
	return encodeSocketBinaryFrame(kind, sequence, payload, defaultSocketMaxBytes)
}

var (
	benchmarkSocketFrame   []byte
	benchmarkSocketPayload = []byte(`{"op":"run.segment","body":{"index":4,"inputs":"~AQIAAwABAg"},"auth":"token"}`)
)

func BenchmarkSocketBinaryFrameEncode(b *testing.B) {
	b.ReportAllocs()
	b.SetBytes(int64(len(benchmarkSocketPayload)))
	for iteration := 0; iteration < b.N; iteration++ {
		var err error
		benchmarkSocketFrame, err = encodeSocketBinaryFrame(socketBinaryCommand, 17, benchmarkSocketPayload, defaultSocketMaxBytes)
		if err != nil {
			b.Fatal(err)
		}
	}
}

func BenchmarkSocketBinaryFrameDecode(b *testing.B) {
	frame, err := encodeSocketBinaryFrame(socketBinaryCommand, 17, benchmarkSocketPayload, defaultSocketMaxBytes)
	if err != nil {
		b.Fatal(err)
	}
	b.ReportAllocs()
	b.SetBytes(int64(len(frame)))
	for iteration := 0; iteration < b.N; iteration++ {
		if _, _, _, problem := decodeSocketBinaryFrame(frame, defaultSocketMaxBytes); problem != nil {
			b.Fatal(problem)
		}
	}
}

func BenchmarkSocketBinaryCommandDecode(b *testing.B) {
	frame, err := encodeSocketBinaryFrame(socketBinaryCommand, 17, benchmarkSocketPayload, defaultSocketMaxBytes)
	if err != nil {
		b.Fatal(err)
	}
	b.ReportAllocs()
	b.SetBytes(int64(len(frame)))
	for iteration := 0; iteration < b.N; iteration++ {
		if _, problem := decodeSocketBinaryCommand(frame, defaultSocketMaxBytes); problem != nil {
			b.Fatal(problem)
		}
	}
}

func BenchmarkSocketBinaryReplyEncode(b *testing.B) {
	reply := successReply("17", map[string]any{"accepted": true, "next_index": 5})
	b.ReportAllocs()
	for iteration := 0; iteration < b.N; iteration++ {
		var err error
		benchmarkSocketFrame, err = encodeSocketBinaryReply(reply, defaultSocketMaxBytes)
		if err != nil {
			b.Fatal(err)
		}
	}
}

func mutateBinaryFrame(frame []byte, index int, value byte) []byte {
	mutated := append([]byte(nil), frame...)
	mutated[index] = value
	return mutated
}

func mutateBinaryLength(frame []byte, length uint32) []byte {
	mutated := append([]byte(nil), frame...)
	binary.BigEndian.PutUint32(mutated[10:14], length)
	return mutated
}
