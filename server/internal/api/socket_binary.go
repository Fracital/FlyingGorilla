package api

import (
	"bytes"
	"encoding/binary"
	"encoding/json"
	"errors"
	"io"
	"strconv"
)

const (
	socketBinaryVersion byte = 2
	socketBinaryHeader       = 14
	socketBinaryCommand byte = 1
	socketBinaryReply   byte = 2
	socketBinaryEvent   byte = 3
)

var socketBinaryMagic = [2]byte{'F', 'G'}

type socketBinaryCommandPayload struct {
	Op   string          `json:"op"`
	Body json.RawMessage `json:"body,omitempty"`
	Auth string          `json:"auth,omitempty"`
}

type socketBinaryReplyPayload struct {
	Event string          `json:"event,omitempty"`
	OK    bool            `json:"ok,omitempty"`
	Body  json.RawMessage `json:"body,omitempty"`
	Error *socketError    `json:"error,omitempty"`
}

func decodeSocketBinaryCommand(frame []byte, maxBytes int64) (socketCommand, *socketError) {
	var command socketCommand
	sequence, kind, payload, problem := decodeSocketBinaryFrame(frame, maxBytes)
	command.ID = strconv.FormatUint(uint64(sequence), 10)
	if problem != nil {
		return command, problem
	}
	if kind != socketBinaryCommand || sequence == 0 {
		return command, &socketError{Code: "invalid_envelope", Message: "Binary command frame is invalid"}
	}

	var binaryCommand socketBinaryCommandPayload
	decoder := json.NewDecoder(bytes.NewReader(payload))
	decoder.DisallowUnknownFields()
	if err := decoder.Decode(&binaryCommand); err != nil {
		return command, &socketError{Code: "invalid_envelope", Message: "Binary command payload is invalid"}
	}
	if err := decoder.Decode(&struct{}{}); !errors.Is(err, io.EOF) {
		return command, &socketError{Code: "invalid_envelope", Message: "Binary command must contain exactly one payload"}
	}
	if !operationPattern.MatchString(binaryCommand.Op) {
		return command, &socketError{Code: "invalid_operation", Message: "Operation name is invalid"}
	}
	if len(binaryCommand.Auth) > 4096 {
		return command, &socketError{Code: "invalid_auth", Message: "Authentication value is too large"}
	}
	command.Version = socketVersion
	command.Op = binaryCommand.Op
	command.Body = binaryCommand.Body
	command.Auth = binaryCommand.Auth
	command.Binary = true
	return command, nil
}

func encodeSocketBinaryReply(reply socketReply, maxBytes int64) ([]byte, error) {
	kind := byte(socketBinaryReply)
	sequence := uint32(0)
	if reply.Event != "" {
		kind = socketBinaryEvent
	} else {
		parsed, err := strconv.ParseUint(reply.ID, 10, 32)
		if err != nil || parsed == 0 {
			return nil, errors.New("socket: binary reply sequence is invalid")
		}
		sequence = uint32(parsed)
	}

	payload := socketBinaryReplyPayload{Event: reply.Event, OK: reply.OK, Error: reply.Error}
	if reply.Body != nil {
		body, err := json.Marshal(reply.Body)
		if err != nil {
			return nil, err
		}
		payload.Body = body
	}
	encodedPayload, err := json.Marshal(payload)
	if err != nil {
		return nil, err
	}
	return encodeSocketBinaryFrame(kind, sequence, encodedPayload, maxBytes)
}

func encodeSocketBinaryFrame(kind byte, sequence uint32, payload []byte, maxBytes int64) ([]byte, error) {
	frameLength := socketBinaryHeader + len(payload)
	if maxBytes <= 0 || int64(frameLength) > maxBytes {
		return nil, errors.New("socket: binary frame is too large")
	}
	frame := make([]byte, frameLength)
	frame[0] = socketBinaryMagic[0]
	frame[1] = socketBinaryMagic[1]
	frame[2] = socketBinaryVersion
	frame[3] = kind
	// Bytes 4 and 5 are flags and reserved space. Version 2 requires zero.
	binary.BigEndian.PutUint32(frame[6:10], sequence)
	binary.BigEndian.PutUint32(frame[10:14], uint32(len(payload)))
	copy(frame[socketBinaryHeader:], payload)
	return frame, nil
}

func decodeSocketBinaryFrame(frame []byte, maxBytes int64) (uint32, byte, []byte, *socketError) {
	if len(frame) < socketBinaryHeader || maxBytes <= 0 || int64(len(frame)) > maxBytes {
		return 0, 0, nil, &socketError{Code: "invalid_envelope", Message: "Binary frame length is invalid"}
	}
	if frame[0] != socketBinaryMagic[0] || frame[1] != socketBinaryMagic[1] || frame[2] != socketBinaryVersion {
		return 0, 0, nil, &socketError{Code: "unsupported_version", Message: "Binary protocol version is not supported"}
	}
	if frame[4] != 0 || frame[5] != 0 {
		return 0, 0, nil, &socketError{Code: "invalid_envelope", Message: "Binary frame flags are invalid"}
	}
	payloadLength := int(binary.BigEndian.Uint32(frame[10:14]))
	if payloadLength != len(frame)-socketBinaryHeader {
		return 0, 0, nil, &socketError{Code: "invalid_envelope", Message: "Binary payload length does not match the frame"}
	}
	return binary.BigEndian.Uint32(frame[6:10]), frame[3], frame[socketBinaryHeader:], nil
}
