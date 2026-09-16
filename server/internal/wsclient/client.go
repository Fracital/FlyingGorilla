// Package wsclient implements the Flying Gorilla fg.v2 WebSocket protocol.
// It is shared by the headless end-to-end runner and integration tests.
package wsclient

import (
	"context"
	"encoding/binary"
	"encoding/json"
	"errors"
	"fmt"
	"net/http"
	"sync/atomic"

	"github.com/coder/websocket"
)

const (
	Subprotocol       = "fg.v2"
	binaryHeader      = 14
	binaryCommand     = 1
	binaryReply       = 2
	binaryEvent       = 3
	maximumFrameBytes = 64 << 10
)

type Error struct {
	Code    string `json:"code"`
	Message string `json:"message"`
}

func (problem *Error) Error() string {
	return problem.Code + ": " + problem.Message
}

type Reply struct {
	Version int             `json:"v"`
	ID      string          `json:"id"`
	Event   string          `json:"event,omitempty"`
	OK      bool            `json:"ok"`
	Body    json.RawMessage `json:"body,omitempty"`
	Error   *Error          `json:"error,omitempty"`
}

type Client struct {
	connection *websocket.Conn
	sequence   atomic.Uint32
	token      string
	boundToken string
}

func Dial(ctx context.Context, socketURL string, header http.Header) (*Client, *http.Response, error) {
	connection, response, err := websocket.Dial(ctx, socketURL, &websocket.DialOptions{
		HTTPHeader:   header,
		Subprotocols: []string{Subprotocol},
	})
	if err != nil {
		return nil, response, err
	}
	if connection.Subprotocol() != Subprotocol {
		connection.CloseNow()
		return nil, response, errors.New("server did not negotiate fg.v2")
	}
	return &Client{connection: connection}, response, nil
}

func (client *Client) SetToken(token string) { client.token = token }

func (client *Client) Close(status websocket.StatusCode, reason string) error {
	return client.connection.Close(status, reason)
}

func (client *Client) CloseNow() { client.connection.CloseNow() }

func (client *Client) ReadEvent(ctx context.Context, event string, body any) error {
	for {
		messageType, payload, err := client.connection.Read(ctx)
		if err != nil {
			return fmt.Errorf("read %s event: %w", event, err)
		}
		if messageType != websocket.MessageBinary {
			return fmt.Errorf("read %s event: unexpected text message", event)
		}
		sequence, kind, payload, err := decodeFrame(payload)
		if err != nil {
			return fmt.Errorf("decode %s event frame: %w", event, err)
		}
		if sequence != 0 || kind != binaryEvent {
			continue
		}
		var reply Reply
		if err := json.Unmarshal(payload, &reply); err != nil {
			return fmt.Errorf("decode %s event: %w", event, err)
		}
		if reply.Event != event {
			continue
		}
		if body == nil || len(reply.Body) == 0 || string(reply.Body) == "null" {
			return nil
		}
		if err := json.Unmarshal(reply.Body, body); err != nil {
			return fmt.Errorf("decode %s event body: %w", event, err)
		}
		return nil
	}
}

func (client *Client) Call(ctx context.Context, operation string, request, response any) error {
	sequence := client.sequence.Add(1)
	if sequence == 0 {
		sequence = client.sequence.Add(1)
	}
	body, err := json.Marshal(request)
	if err != nil {
		return fmt.Errorf("encode %s: %w", operation, err)
	}
	auth := client.token
	if auth == client.boundToken {
		auth = ""
	}
	command := struct {
		Op   string          `json:"op"`
		Body json.RawMessage `json:"body"`
		Auth string          `json:"auth,omitempty"`
	}{operation, body, auth}
	payload, err := json.Marshal(command)
	if err != nil {
		return fmt.Errorf("encode envelope: %w", err)
	}
	frame, err := encodeFrame(binaryCommand, sequence, payload)
	if err != nil {
		return fmt.Errorf("encode %s frame: %w", operation, err)
	}
	if err := client.connection.Write(ctx, websocket.MessageBinary, frame); err != nil {
		return fmt.Errorf("write %s: %w", operation, err)
	}
	var reply Reply
	for {
		messageType, payload, err := client.connection.Read(ctx)
		if err != nil {
			return fmt.Errorf("read %s: %w", operation, err)
		}
		if messageType != websocket.MessageBinary {
			return fmt.Errorf("read %s: unexpected text reply", operation)
		}
		receivedSequence, kind, payload, err := decodeFrame(payload)
		if err != nil {
			return fmt.Errorf("decode %s frame: %w", operation, err)
		}
		if kind == binaryEvent {
			continue
		}
		if kind != binaryReply || receivedSequence != sequence {
			return fmt.Errorf("%s reply correlation mismatch", operation)
		}
		var incoming Reply
		if err := json.Unmarshal(payload, &incoming); err != nil {
			return fmt.Errorf("decode %s reply: %w", operation, err)
		}
		reply = incoming
		break
	}
	if !reply.OK {
		if reply.Error == nil {
			return fmt.Errorf("%s failed without an error", operation)
		}
		return reply.Error
	}
	if auth != "" {
		client.boundToken = auth
	}
	if response == nil || len(reply.Body) == 0 || string(reply.Body) == "null" {
		return nil
	}
	if err := json.Unmarshal(reply.Body, response); err != nil {
		return fmt.Errorf("decode %s body: %w", operation, err)
	}
	return nil
}

func encodeFrame(kind byte, sequence uint32, payload []byte) ([]byte, error) {
	if len(payload)+binaryHeader > maximumFrameBytes {
		return nil, errors.New("frame is too large")
	}
	frame := make([]byte, binaryHeader+len(payload))
	frame[0] = 'F'
	frame[1] = 'G'
	frame[2] = 2
	frame[3] = kind
	binary.BigEndian.PutUint32(frame[6:10], sequence)
	binary.BigEndian.PutUint32(frame[10:14], uint32(len(payload)))
	copy(frame[binaryHeader:], payload)
	return frame, nil
}

func decodeFrame(frame []byte) (uint32, byte, []byte, error) {
	if len(frame) < binaryHeader || len(frame) > maximumFrameBytes {
		return 0, 0, nil, errors.New("frame length is invalid")
	}
	if frame[0] != 'F' || frame[1] != 'G' || frame[2] != 2 || frame[4] != 0 || frame[5] != 0 {
		return 0, 0, nil, errors.New("frame header is invalid")
	}
	payloadLength := int(binary.BigEndian.Uint32(frame[10:14]))
	if payloadLength != len(frame)-binaryHeader {
		return 0, 0, nil, errors.New("payload length does not match frame")
	}
	return binary.BigEndian.Uint32(frame[6:10]), frame[3], frame[binaryHeader:], nil
}
