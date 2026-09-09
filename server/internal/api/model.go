package api

import (
	"errors"
	"strings"
	"unicode"
	"unicode/utf8"
)

type ConfigValue struct {
	Key   string `json:"key"`
	Value string `json:"value"`
}

func reconstructedConfig() []ConfigValue {
	return []ConfigValue{
		{"GameMachineType", "1"}, {"Survey", "true"},
		{"AdFrequency", "2.5"}, {"AdScoreDivide", "100"},
		{"LevelModeSpeed0", "25"}, {"LevelModeSpeed10", "30"},
		{"LevelModeSpeed20", "25"}, {"LevelModeSpeed30", "30"},
		{"LevelModeSpeed40", "40"}, {"LevelModeSpeed50", "60"},
		{"EndlessModeStartSpeed", "25"}, {"EndlessModeStartSpeedUp", "0.8"},
		{"EndlessModeSpeedUp", "0.8"}, {"EndlessModeObstacleInterval", "14"},
		{"LevelModeObstacleInterval", "14"}, {"SlotPayoutMultiplierBase", "0.95"},
	}
}

func normalizeName(value string) (string, error) {
	if !utf8.ValidString(value) {
		return "", errors.New("display_name must be valid Unicode")
	}
	for _, char := range value {
		if unicode.IsControl(char) || unicode.Is(unicode.Cf, char) || char == '<' || char == '>' {
			return "", errors.New("display_name cannot contain controls or markup")
		}
	}
	value = strings.TrimSpace(value)
	if utf8.RuneCountInString(value) < 1 || utf8.RuneCountInString(value) > 32 {
		return "", errors.New("display_name must contain 1 to 32 Unicode characters")
	}
	return value, nil
}
