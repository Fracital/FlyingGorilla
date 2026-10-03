package main

import (
	"fmt"
	"os"
	"strconv"

	"fg-api/internal/sim"
)

func main() {
	raw, _ := os.Open(os.Args[1])
	config, err := sim.LoadConfig(raw)
	if err != nil { panic(err) }
	seed, _ := strconv.ParseUint(os.Args[2], 10, 64)
	levelNum, _ := strconv.Atoi(os.Args[3])
	level, err := sim.GenerateLevel(config, seed, levelNum)
	if err != nil { panic(err) }
	for _, obstacle := range level.Obstacles {
		name := "GOAL"
		if obstacle.PartIndex >= 0 { name = config.SeedParts[obstacle.PartIndex].ID }
		fmt.Printf("posZ=%8.3f %s\n", obstacle.PosZ, name)
	}
}
