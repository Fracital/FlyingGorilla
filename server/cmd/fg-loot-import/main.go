// Command fg-loot-import installs an authored loot revision into Postgres.
// Draws read the active revision from the database, so a table can be replaced
// without redeploying the server.
package main

import (
	"context"
	"flag"
	"fmt"
	"log"
	"os"
	"sort"
	"time"

	"fg-api/internal/loot"
	"fg-api/internal/pg"
)

func main() {
	log.SetFlags(0)
	path := flag.String("config", "", "path to a loot configuration JSON file")
	activate := flag.Bool("activate", true, "point the live revision at this import")
	flag.Parse()
	if *path == "" {
		log.Fatal("fg-loot-import: -config is required")
	}
	if err := run(*path, *activate); err != nil {
		log.Fatalf("fg-loot-import: %v", err)
	}
}

func run(path string, activate bool) error {
	file, err := os.Open(path)
	if err != nil {
		return fmt.Errorf("cannot open %s", path)
	}
	config, err := loot.LoadJSON(file)
	closeErr := file.Close()
	if err != nil {
		return err
	}
	if closeErr != nil {
		return closeErr
	}

	pgConfig, err := pg.ConfigFromEnv()
	if err != nil {
		return err
	}
	ctx, cancel := context.WithTimeout(context.Background(), 30*time.Second)
	defer cancel()
	pool, err := pg.Connect(ctx, pgConfig)
	if err != nil {
		return fmt.Errorf("database connection failed")
	}
	defer pool.Close()

	store := loot.NewStore(pool)
	if err := store.Install(ctx, config, activate); err != nil {
		return err
	}

	containers := make([]string, 0, len(config.Tables))
	for containerID := range config.Tables {
		containers = append(containers, containerID)
	}
	sort.Strings(containers)
	log.Printf("installed revision %q (%d table(s), active=%t)", config.Revision, len(containers), activate)
	for _, containerID := range containers {
		table := config.Tables[containerID]
		for _, reward := range table.Rewards {
			log.Printf("  %s -> %s x%d (%.1f%%)", containerID, reward.ItemID, reward.Quantity,
				100*float64(reward.Weight)/float64(table.TotalWeight))
		}
	}
	return nil
}
