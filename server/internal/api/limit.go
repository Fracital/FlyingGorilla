package api

import (
	"net"
	"net/http"
	"net/netip"
	"sync"
	"time"
)

type rateWindow struct {
	start time.Time
	count int
}
type limiter struct {
	mutex          sync.Mutex
	windows        map[string]rateWindow
	rate, capacity int
	swept          time.Time
}

func newLimiter(rate, capacity int) *limiter {
	return &limiter{windows: make(map[string]rateWindow), rate: rate, capacity: capacity}
}
func (limits *limiter) allow(key string, now time.Time) bool {
	limits.mutex.Lock()
	defer limits.mutex.Unlock()
	if now.Sub(limits.swept) >= time.Minute {
		for id, window := range limits.windows {
			if now.Sub(window.start) >= time.Minute {
				delete(limits.windows, id)
			}
		}
		limits.swept = now
	}
	window, found := limits.windows[key]
	if !found && len(limits.windows) >= limits.capacity {
		return false
	}
	if !found || now.Sub(window.start) >= time.Minute {
		window = rateWindow{start: now}
	}
	if window.count >= limits.rate {
		return false
	}
	window.count++
	limits.windows[key] = window
	return true
}
func clientIP(request *http.Request, trusted netip.Prefix) string {
	host, _, err := net.SplitHostPort(request.RemoteAddr)
	if err != nil {
		return "unknown"
	}
	address, err := netip.ParseAddr(host)
	if err != nil {
		return "unknown"
	}
	if trusted.IsValid() && trusted.Contains(address) {
		if forwarded, err := netip.ParseAddr(request.Header.Get("X-Real-IP")); err == nil {
			address = forwarded
		}
	}
	return address.Unmap().String()
}
