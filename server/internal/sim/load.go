package sim

import (
	"encoding/json"
	"fmt"
	"io"
)

// LoadConfig reads the simulation config GorillaEye validates against. It is
// fail-closed: an unusable file must stop startup rather than silently validate
// runs against different numbers than the client played.
func LoadConfig(reader io.Reader) (Config, error) {
	decoder := json.NewDecoder(io.LimitReader(reader, 1<<20))
	decoder.DisallowUnknownFields()

	var config Config
	if err := decoder.Decode(&config); err != nil {
		return Config{}, fmt.Errorf("sim: decode config: %w", err)
	}
	if decoder.More() {
		return Config{}, fmt.Errorf("sim: config must be a single JSON object")
	}
	if err := config.Validate(); err != nil {
		return Config{}, err
	}
	if len(config.SeedParts) > 1024 {
		return Config{}, ErrInvalidConfig
	}
	seen := make(map[string]struct{}, len(config.SeedParts))
	for _, part := range config.SeedParts {
		if part.ID == "" {
			return Config{}, ErrInvalidConfig
		}
		if _, duplicate := seen[part.ID]; duplicate {
			return Config{}, fmt.Errorf("sim: duplicate seed part %q", part.ID)
		}
		seen[part.ID] = struct{}{}
	}
	return config, nil
}
