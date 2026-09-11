.PHONY: test build check race vet syntax db-up db-down db-reset

test:
	CGO_ENABLED=0 go test ./... -count=1
	python3 -m unittest discover -s deploy -p 'test_*.py' -v

build:
	CGO_ENABLED=0 go build -trimpath -o bin/fg-api ./cmd/fg-api

race:
	CGO_ENABLED=1 go test -race ./... -count=1

vet:
	go vet ./...

syntax:
	bash -n deploy/publish-latest.sh
	python3 -m py_compile deploy/publish_latest.py

db-up:
	docker compose -f docker-compose.dev.yml up -d --wait

db-down:
	docker compose -f docker-compose.dev.yml down

# Destroys local dev data only; deploy never uses this compose file.
db-reset:
	docker compose -f docker-compose.dev.yml down -v
	docker compose -f docker-compose.dev.yml up -d --wait

check: test race vet syntax build
