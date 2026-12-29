# 0003. HTTPS with the server's own certificate, pinned by each PC

**Status:** Accepted 2026-12-29. Taken over from TinapayanMMS.

## Decision

- The server makes its own certificate and serves HTTPS alone on port 5294. The one exception is the clocks' port (0018).
- Each PC keeps the certificate's SHA-256 fingerprint. It's shown the first time the app connects, to compare with what
  setup showed on the server's PC, and `Client` refuses any other certificate from then on.

## Why

Passwords and pay cross the shop's network, and the server has no public name to get a public certificate for.
