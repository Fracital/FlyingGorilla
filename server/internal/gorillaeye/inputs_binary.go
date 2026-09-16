package gorillaeye

import (
	"encoding/binary"
	"errors"
	"fmt"

	"fg-api/internal/sim"
)

const (
	binaryInputsVersion byte = 1
	binaryInputsRaw     byte = 0
	binaryInputsRLE     byte = 1
	binaryInputsDelta   byte = 2
	binaryInputsHeader       = 4
	deltaBlockSize           = 8
)

var (
	ErrBinaryInputsEmpty       = errors.New("gorillaeye: empty binary input trace")
	ErrBinaryInputsMalformed   = errors.New("gorillaeye: malformed binary input trace")
	ErrBinaryInputsUnsupported = errors.New("gorillaeye: unsupported binary input codec")
)

// EncodeBinaryInputs returns the smallest canonical lossless representation.
// The four-byte header is version, codec, and big-endian decoded tick count.
func EncodeBinaryInputs(inputs []sim.QuantizedInput) ([]byte, error) {
	if len(inputs) == 0 {
		return nil, ErrBinaryInputsEmpty
	}
	if len(inputs) > int(^uint16(0)) {
		return nil, ErrInputsTooLong
	}
	for _, input := range inputs {
		if input < -100 || input > 100 {
			return nil, fmt.Errorf("%w: input value out of range", ErrBinaryInputsMalformed)
		}
	}

	codec, size := selectBinaryInputCodec(inputs)

	encoded := make([]byte, size)
	encoded[0] = binaryInputsVersion
	encoded[1] = codec
	binary.BigEndian.PutUint16(encoded[2:4], uint16(len(inputs)))
	switch codec {
	case binaryInputsRaw:
		for index, input := range inputs {
			encoded[binaryInputsHeader+index] = byte(input)
		}
	case binaryInputsRLE:
		encodeRLEPayload(encoded[binaryInputsHeader:], inputs)
	case binaryInputsDelta:
		encodeDeltaPayload(encoded[binaryInputsHeader:], inputs)
	}
	return encoded, nil
}

// DecodeBinaryInputs validates and expands one binary input trace. maxTicks is
// checked before allocating so a frame cannot force an unbounded expansion.
func DecodeBinaryInputs(encoded []byte, maxTicks int) ([]sim.QuantizedInput, error) {
	if len(encoded) < binaryInputsHeader {
		return nil, ErrBinaryInputsMalformed
	}
	if encoded[0] != binaryInputsVersion {
		return nil, ErrBinaryInputsUnsupported
	}
	tickCount := int(binary.BigEndian.Uint16(encoded[2:4]))
	if tickCount == 0 {
		return nil, ErrBinaryInputsEmpty
	}
	if maxTicks <= 0 || tickCount > maxTicks {
		return nil, ErrInputsTooLong
	}

	inputs := make([]sim.QuantizedInput, tickCount)
	payload := encoded[binaryInputsHeader:]
	var err error
	switch encoded[1] {
	case binaryInputsRaw:
		err = decodeRawPayload(inputs, payload)
	case binaryInputsRLE:
		err = decodeRLEPayload(inputs, payload)
	case binaryInputsDelta:
		err = decodeDeltaPayload(inputs, payload)
	default:
		return nil, ErrBinaryInputsUnsupported
	}
	if err != nil {
		return nil, err
	}
	codec, size := selectBinaryInputCodec(inputs)
	if encoded[1] != codec || len(encoded) != size {
		return nil, ErrBinaryInputsMalformed
	}
	return inputs, nil
}

func selectBinaryInputCodec(inputs []sim.QuantizedInput) (byte, int) {
	rawSize := binaryInputsHeader + len(inputs)
	rleSize := binaryInputsHeader + rlePayloadSize(inputs)
	deltaSize := binaryInputsHeader + deltaPayloadSize(inputs)
	codec := byte(binaryInputsRaw)
	size := rawSize
	if rleSize < size {
		codec, size = binaryInputsRLE, rleSize
	}
	if deltaSize < size {
		codec, size = binaryInputsDelta, deltaSize
	}
	return codec, size
}

func rlePayloadSize(inputs []sim.QuantizedInput) int {
	size := 0
	for index := 0; index < len(inputs); {
		count := 1
		for index+count < len(inputs) && inputs[index+count] == inputs[index] && count < 255 {
			count++
		}
		size += 2
		index += count
	}
	return size
}

func encodeRLEPayload(target []byte, inputs []sim.QuantizedInput) {
	offset := 0
	for index := 0; index < len(inputs); {
		count := 1
		for index+count < len(inputs) && inputs[index+count] == inputs[index] && count < 255 {
			count++
		}
		target[offset] = byte(count)
		target[offset+1] = byte(inputs[index])
		offset += 2
		index += count
	}
}

func decodeRawPayload(target []sim.QuantizedInput, payload []byte) error {
	if len(payload) != len(target) {
		return ErrBinaryInputsMalformed
	}
	for index, value := range payload {
		input := sim.QuantizedInput(int8(value))
		if input < -100 || input > 100 {
			return ErrBinaryInputsMalformed
		}
		target[index] = input
	}
	return nil
}

func decodeRLEPayload(target []sim.QuantizedInput, payload []byte) error {
	if len(payload) == 0 || len(payload)%2 != 0 {
		return ErrBinaryInputsMalformed
	}
	offset := 0
	previousCount := 0
	var previousInput sim.QuantizedInput
	for index := 0; index < len(payload); index += 2 {
		count := int(payload[index])
		input := sim.QuantizedInput(int8(payload[index+1]))
		if count == 0 || input < -100 || input > 100 || offset+count > len(target) ||
			(index > 0 && input == previousInput && previousCount != 255) {
			return ErrBinaryInputsMalformed
		}
		for end := offset + count; offset < end; offset++ {
			target[offset] = input
		}
		previousCount = count
		previousInput = input
	}
	if offset != len(target) {
		return ErrBinaryInputsMalformed
	}
	return nil
}

func deltaPayloadSize(inputs []sim.QuantizedInput) int {
	size := 1
	for start := 1; start < len(inputs); start += deltaBlockSize {
		count := minInt(deltaBlockSize, len(inputs)-start)
		width := deltaBlockWidth(inputs, start, count)
		size += 1 + (count*width+7)/8
	}
	return size
}

func encodeDeltaPayload(target []byte, inputs []sim.QuantizedInput) {
	target[0] = byte(inputs[0])
	offset := 1
	for start := 1; start < len(inputs); start += deltaBlockSize {
		count := minInt(deltaBlockSize, len(inputs)-start)
		width := deltaBlockWidth(inputs, start, count)
		target[offset] = byte((count-1)<<4 | width)
		offset++
		bitOffset := 0
		for index := 0; index < count; index++ {
			delta := int(inputs[start+index]) - int(inputs[start+index-1])
			writePackedBits(target[offset:], bitOffset, width, zigZag(delta))
			bitOffset += width
		}
		offset += (bitOffset + 7) / 8
	}
}

func decodeDeltaPayload(target []sim.QuantizedInput, payload []byte) error {
	if len(payload) == 0 {
		return ErrBinaryInputsMalformed
	}
	first := sim.QuantizedInput(int8(payload[0]))
	if first < -100 || first > 100 {
		return ErrBinaryInputsMalformed
	}
	target[0] = first
	inputOffset := 1
	payloadOffset := 1
	for inputOffset < len(target) {
		if payloadOffset >= len(payload) {
			return ErrBinaryInputsMalformed
		}
		header := payload[payloadOffset]
		payloadOffset++
		count := int(header>>4) + 1
		width := int(header & 0x0f)
		expectedCount := minInt(deltaBlockSize, len(target)-inputOffset)
		if count != expectedCount || width > 9 {
			return ErrBinaryInputsMalformed
		}
		byteCount := (count*width + 7) / 8
		if payloadOffset+byteCount > len(payload) {
			return ErrBinaryInputsMalformed
		}
		maximum := uint32(0)
		for index := 0; index < count; index++ {
			value := readPackedBits(payload[payloadOffset:payloadOffset+byteCount], index*width, width)
			if value > maximum {
				maximum = value
			}
			delta := unZigZag(value)
			next := int(target[inputOffset-1]) + delta
			if next < -100 || next > 100 {
				return ErrBinaryInputsMalformed
			}
			target[inputOffset] = sim.QuantizedInput(next)
			inputOffset++
		}
		if bitWidth(maximum) != width || hasNonzeroPadding(payload[payloadOffset:payloadOffset+byteCount], count*width) {
			return ErrBinaryInputsMalformed
		}
		payloadOffset += byteCount
	}
	if payloadOffset != len(payload) {
		return ErrBinaryInputsMalformed
	}
	return nil
}

func deltaBlockWidth(inputs []sim.QuantizedInput, start, count int) int {
	maximum := uint32(0)
	for index := 0; index < count; index++ {
		delta := int(inputs[start+index]) - int(inputs[start+index-1])
		if encoded := zigZag(delta); encoded > maximum {
			maximum = encoded
		}
	}
	return bitWidth(maximum)
}

func bitWidth(value uint32) int {
	width := 0
	for value > 0 {
		width++
		value >>= 1
	}
	return width
}

func hasNonzeroPadding(payload []byte, bitCount int) bool {
	if len(payload) == 0 || bitCount%8 == 0 {
		return false
	}
	mask := byte(0xff << (bitCount % 8))
	return payload[len(payload)-1]&mask != 0
}

func writePackedBits(target []byte, bitOffset, width int, value uint32) {
	for bit := 0; bit < width; bit++ {
		if value&(1<<bit) != 0 {
			target[(bitOffset+bit)/8] |= 1 << ((bitOffset + bit) % 8)
		}
	}
}

func readPackedBits(source []byte, bitOffset, width int) uint32 {
	var value uint32
	for bit := 0; bit < width; bit++ {
		if source[(bitOffset+bit)/8]&(1<<((bitOffset+bit)%8)) != 0 {
			value |= 1 << bit
		}
	}
	return value
}

func zigZag(value int) uint32 {
	return uint32((value << 1) ^ (value >> 31))
}

func unZigZag(value uint32) int {
	return int(value>>1) ^ -int(value&1)
}

func minInt(left, right int) int {
	if left < right {
		return left
	}
	return right
}
