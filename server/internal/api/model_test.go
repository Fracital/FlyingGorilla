package api

import (
	"strings"
	"testing"
)

func TestNormalizeName(t *testing.T) {
	for _, value := range []string{" Toucan ", "Player", strings.Repeat("\u754c", 32)} {
		got, err := normalizeName(value)
		if err != nil || got != strings.TrimSpace(value) {
			t.Fatalf("valid name rejected: %q %v", got, err)
		}
	}
	for _, value := range []string{" ", "<b>Toucan</b>", "bad\nname", "bad\u202ename", strings.Repeat("\u754c", 33), string([]byte{255})} {
		if _, err := normalizeName(value); err == nil {
			t.Fatalf("unsafe name accepted: %q", value)
		}
	}
}
