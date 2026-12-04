"""Loopback-only development transport. No credentials or permissive adapters are supplied."""
import ipaddress
import json
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlsplit

from ranked import Principal, RankedError


class DenyAdmission:
    def ready(self):
        return False


class RejectIdentity:
    def authenticate(self, bearer_token):
        raise RankedError("Identity provider is not configured")


class LocalRankedServer(ThreadingHTTPServer):
    daemon_threads = True

    def __init__(self, address, service, identity=None, admission=None):
        # This development transport has neither TLS nor production hardening.
        # Do not make it reachable via an interface or wildcard address.
        if not ipaddress.ip_address(address[0]).is_loopback:
            raise ValueError("Development transport must bind to a loopback address")
        self.service = service
        self.identity = identity or RejectIdentity()
        self.admission = admission or DenyAdmission()
        super().__init__(address, RankedHandler)


class RankedHandler(BaseHTTPRequestHandler):
    server_version = "RankedLocal/0.1"
    sys_version = ""

    def log_message(self, format, *args):
        # Never log authentication headers or request payloads.
        return

    def respond(self, status, payload):
        body = json.dumps(payload, separators=(",", ":")).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(body)

    def principal(self):
        authorization = self.headers.get("Authorization", "")
        if not authorization.startswith("Bearer ") or len(authorization) > 8192:
            raise RankedError("Authentication required")
        token = authorization[7:]
        if not token:
            raise RankedError("Authentication required")
        principal = self.server.identity.authenticate(token)
        if not isinstance(principal, Principal) or not principal.subject:
            raise RankedError("Authentication rejected")
        return principal

    def read_payload(self):
        if self.headers.get_content_type() != "application/json":
            raise ValueError("Expected JSON")
        size = int(self.headers.get("Content-Length", "0"))
        if size <= 0 or size > 4096:
            raise ValueError("Invalid body size")
        data = json.loads(self.rfile.read(size))
        if not isinstance(data, dict):
            raise ValueError("Expected object")
        return data

    def do_GET(self):
        path = urlsplit(self.path)
        if path.path == "/v1/readiness":
            try:
                self.principal()
            except RankedError:
                return self.respond(401, {"error": "unauthorized"})
            ready = bool(self.server.admission.ready())
            return self.respond(200, {"ranked_available": ready})
        if path.path not in ("/v1/profile", "/v1/queue"):
            return self.respond(404, {"error": "not_found"})
        try:
            principal = self.principal()
        except RankedError:
            return self.respond(401, {"error": "unauthorized"})
        season = parse_qs(path.query).get("season", [""])[0]
        if not season:
            return self.respond(400, {"error": "invalid_request"})
        if path.path == "/v1/profile":
            return self.respond(200, {"profile": self.server.service.profile(principal, season)})
        return self.respond(200, self.server.service.queue_status(principal, season))

    def do_POST(self):
        if self.path != "/v1/queue":
            return self.respond(404, {"error": "not_found"})
        if not self.server.admission.ready():
            return self.respond(503, {"error": "ranked_unavailable"})
        try:
            principal = self.principal()
        except RankedError:
            return self.respond(401, {"error": "unauthorized"})
        try:
            body = self.read_payload()
            if set(body) != {"season", "region", "size", "latency_ms"} or not isinstance(body['season'], str) or not isinstance(body['region'], str) or type(body['size']) is not int or type(body['latency_ms']) is not int:
                raise ValueError("Invalid fields")
            self.server.service.enqueue(principal, body['season'], body['region'], body['size'], body['latency_ms'])
        except (ValueError, KeyError, json.JSONDecodeError):
            return self.respond(400, {"error": "invalid_request"})
        except RankedError:
            return self.respond(409, {"error": "queue_rejected"})
        return self.respond(201, {"state": "queued"})

    def do_DELETE(self):
        path = urlsplit(self.path)
        if path.path != "/v1/queue":
            return self.respond(404, {"error": "not_found"})
        try:
            principal = self.principal()
        except RankedError:
            return self.respond(401, {"error": "unauthorized"})
        season = parse_qs(path.query).get("season", [""])[0]
        if not season:
            return self.respond(400, {"error": "invalid_request"})
        self.server.service.dequeue(principal, season)
        return self.respond(200, {"state": "idle"})
