// Package fgrand is the deterministic PRNG shared with the Unity client.
// Any change here must be mirrored in Assets/Scripts/Assembly-CSharp/FgRandom.cs
// and re-verified against testdata/fgrand-parity.json.
package fgrand

import (
	"crypto/hmac"
	"crypto/sha256"
	"encoding/binary"
)

// Generator is splitmix64. It is small enough to reimplement identically in C#
// and has no platform-dependent state.
type Generator struct {
	state uint64
}

func New(seed uint64) *Generator { return &Generator{state: seed} }

// Seed derives a run seed from a server secret so the seed never has to be stored.
func Seed(secret []byte, label, runID string) uint64 {
	mac := hmac.New(sha256.New, secret)
	mac.Write([]byte("fg-api/" + label + "/v1:" + runID))
	return binary.BigEndian.Uint64(mac.Sum(nil)[:8])
}

func (generator *Generator) NextUint64() uint64 {
	generator.state += 0x9E3779B97F4A7C15
	value := generator.state
	value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9
	value = (value ^ (value >> 27)) * 0x94D049BB133111EB
	return value ^ (value >> 31)
}

func (generator *Generator) NextUint32() uint32 {
	return uint32(generator.NextUint64() >> 32)
}

// Range returns a value in [min, max). Rejection sampling keeps it unbiased and
// bit-identical to the C# implementation.
func (generator *Generator) Range(min, max int) int {
	if max <= min {
		return min
	}
	bound := uint32(max - min)
	threshold := uint32((1 << 32) % uint64(bound))
	for {
		draw := generator.NextUint32()
		if draw >= threshold {
			return min + int(draw%bound)
		}
	}
}

// NextFloat returns a value in [0, 1) using 24 bits, which float32 represents exactly.
func (generator *Generator) NextFloat() float32 {
	return float32(generator.NextUint64()>>40) / 16777216.0
}
