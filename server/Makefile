.PHONY: test build check race vet syntax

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

check: test race vet syntax build
