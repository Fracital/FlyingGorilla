// Package wsclient implements the Flying Gorilla fg.v1 WebSocket protocol.
// It is shared by the headless end-to-end runner and integration tests.
package wsclient

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"net/http"
	"sync/atomic"

	"github.com/coder/websocket"
)

const Subprotocol = "fg.v1"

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
	sequence   atomic.Uint64
	token      string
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
		return nil, response, errors.New("server did not negotiate fg.v1")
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
		if messageType != websocket.MessageText {
			return fmt.Errorf("read %s event: unexpected binary message", event)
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
	id := fmt.Sprintf("headless-%d", client.sequence.Add(1))
	body, err := json.Marshal(request)
	if err != nil {
		return fmt.Errorf("encode %s: %w", operation, err)
	}
	command := struct {
		Version int             `json:"v"`
		ID      string          `json:"id"`
		Op      string          `json:"op"`
		Body    json.RawMessage `json:"body"`
		Auth    string          `json:"auth,omitempty"`
	}{1, id, operation, body, client.token}
	payload, err := json.Marshal(command)
	if err != nil {
		return fmt.Errorf("encode envelope: %w", err)
	}
	if err := client.connection.Write(ctx, websocket.MessageText, payload); err != nil {
		return fmt.Errorf("write %s: %w", operation, err)
	}
	var reply Reply
	for {
		messageType, payload, err := client.connection.Read(ctx)
		if err != nil {
			return fmt.Errorf("read %s: %w", operation, err)
		}
		if messageType != websocket.MessageText {
			return fmt.Errorf("read %s: unexpected binary reply", operation)
		}
		var incoming Reply
		if err := json.Unmarshal(payload, &incoming); err != nil {
			return fmt.Errorf("decode %s reply: %w", operation, err)
		}
		if incoming.Event != "" {
			continue
		}
		if incoming.ID != id || incoming.Version != 1 {
			return fmt.Errorf("%s reply correlation mismatch", operation)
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
	if response == nil || len(reply.Body) == 0 || string(reply.Body) == "null" {
		return nil
	}
	if err := json.Unmarshal(reply.Body, response); err != nil {
		return fmt.Errorf("decode %s body: %w", operation, err)
	}
	return nil
}
