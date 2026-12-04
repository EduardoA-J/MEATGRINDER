import json
import tempfile
import threading
import time
import unittest
import urllib.error
import urllib.request
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from local_http import LocalRankedServer
from ranked import Principal, RankedError, RankedService


class FixtureIdentity:
    def authenticate(self, bearer_token):
        if bearer_token != "unit-test-token":
            raise RankedError("invalid")
        return Principal("verified-test-user")


class FixtureAdmission:
    def ready(self):
        return True


class HttpTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.service = RankedService(str(Path(self.temp.name) / "ranked.sqlite"))
        self.service.create_season("s1", int(time.time()) - 5, int(time.time()) + 500, "test")
        self.servers = []

    def tearDown(self):
        for server, thread in self.servers:
            server.shutdown()
            server.server_close()
            thread.join()
        self.temp.cleanup()

    def start(self, **kwargs):
        server = LocalRankedServer(("127.0.0.1", 0), self.service, **kwargs)
        thread = threading.Thread(target=server.serve_forever, daemon=True)
        thread.start()
        self.servers.append((server, thread))
        return f"http://127.0.0.1:{server.server_port}"

    def request(self, url, method="GET", data=None, token=None):
        headers = {}
        if token:
            headers['Authorization'] = "Bearer " + token
        if data is not None:
            headers['Content-Type'] = 'application/json'
            data = json.dumps(data).encode()
        req = urllib.request.Request(url, data=data, headers=headers, method=method)
        try:
            response = urllib.request.urlopen(req, timeout=3)
        except urllib.error.HTTPError as error:
            response = error
        with response:
            return response.status, json.load(response)

    def test_default_is_unavailable_and_rejects_identity(self):
        url = self.start()
        self.assertEqual(self.request(url + "/v1/readiness")[0], 401)
        self.assertEqual(self.request(url + "/v1/queue", "POST", {}, "anything")[0], 503)
        self.assertEqual(self.request(url + "/v1/profile?season=s1", token="anything")[0], 401)

    def test_authenticated_queue_over_real_http_with_injected_test_adapters(self):
        url = self.start(identity=FixtureIdentity(), admission=FixtureAdmission())
        self.assertEqual(self.request(url + "/v1/readiness", token="unit-test-token"), (200, {"ranked_available": True}))
        body = {"season": "s1", "region": "east", "size": 2, "latency_ms": 45}
        self.assertEqual(self.request(url + "/v1/queue", "POST", body, "bad")[0], 401)
        self.assertEqual(self.request(url + "/v1/queue", "POST", dict(body, player="other"), "unit-test-token")[0], 400)
        self.assertEqual(self.request(url + "/v1/queue", "POST", body, "unit-test-token")[0], 201)
        status, queue = self.request(url + "/v1/queue?season=s1", token="unit-test-token")
        self.assertEqual((status, queue['state']), (200, "queued"))
        status, profile = self.request(url + "/v1/profile?season=s1", token="unit-test-token")
        self.assertEqual((status, profile['profile']['mmr']), (200, 1000))
        self.assertEqual(self.request(url + "/v1/queue?season=s1", "DELETE", token="unit-test-token"), (200, {"state": "idle"}))

    def test_refuses_non_loopback_binding(self):
        with self.assertRaises(ValueError):
            LocalRankedServer(("0.0.0.0", 0), self.service)


if __name__ == "__main__":
    unittest.main()
