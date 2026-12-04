import json
import os
from pathlib import Path
import shutil
import socket
import subprocess
import sys
import tempfile
import unittest


WATCHDOG = Path(__file__).resolve().parents[1] / "scripts/self-hosted/openjibo-watchdog.sh"
API = "a" * 64
POSTGRES = "b" * 64


@unittest.skipUnless(sys.platform.startswith("linux") and shutil.which("flock"), "Linux flock required")
class WatchdogTests(unittest.TestCase):
    def run_watchdog(self, **settings):
        with tempfile.TemporaryDirectory() as directory, socket.socket(socket.AF_UNIX) as endpoint_socket:
            root = Path(directory)
            socket_path = root / "docker.sock"
            endpoint_socket.bind(str(socket_path))
            endpoint = f"unix://{socket_path}"
            calls = root / "calls"
            stub = root / "docker"
            stub.write_text(f"#!{sys.executable}\n" + """
import json, os, sys
from pathlib import Path

args = sys.argv[1:]
log = Path(os.environ["CALLS"])
previous = log.read_text() if log.exists() else ""
with log.open("a") as stream:
    stream.write(json.dumps([Path(sys.argv[0]).name, *args]) + "\\n")
config = json.loads(os.environ["CONFIG"])
if Path(sys.argv[0]).name == "curl":
    print(config.get("http", "200") if args[-1].endswith("/health") else "404", end="")
    sys.exit(config.get("curl_exit", 0))
if args == ["context", "show"]:
    print("fixture")
    sys.exit(0)
if args[:2] == ["context", "inspect"] and args[-1] == "fixture":
    print(config.get("context_endpoint", os.environ["EXPECTED_DOCKER_HOST"]))
    sys.exit(0)
if args[:2] != ["--host", os.environ["EXPECTED_DOCKER_HOST"]] or "DOCKER_HOST" in os.environ or "DOCKER_CONTEXT" in os.environ:
    sys.exit(92)
args = args[2:]
inspected = any(entry[:4] == ["docker", "--host", os.environ["EXPECTED_DOCKER_HOST"], "inspect"]
                for entry in map(json.loads, previous.splitlines()))
if args[:3] == ["compose", "--profile", "self-hosted"]:
    if args[3] == "ps":
        name = args[-1]
        if name == "api" and config.get("replace_api") and inspected:
            print("c" * 64)
        elif name == "api" and config.get("stop_api") and inspected:
            print("")
        else:
            print("a" * 64 if name == "api" else "b" * 64)
    elif args[3:] == ["port", "api", "8080"]:
        print(config.get("binding", "0.0.0.0:18080"))
    else:
        sys.exit(90)
elif args[0] == "inspect":
    print(config.get("postgres", "healthy"))
elif args[0] != "restart":
    sys.exit(91)
""", encoding="utf-8")
            stub.chmod(0o700)
            (root / "curl").symlink_to(stub)
            launch_env = {**os.environ, "PATH": f"{root}:{os.environ['PATH']}",
                          "OPENJIBO_REPO_DIR": directory, "CALLS": str(calls),
                          "CONFIG": json.dumps(settings), "EXPECTED_DOCKER_HOST": endpoint}
            launch_env.pop("DOCKER_HOST", None)
            launch_env.pop("DOCKER_CONTEXT", None)
            if not settings.get("configured_context"):
                launch_env["DOCKER_HOST"] = settings.get("docker_host", endpoint)
            if settings.get("named_context"):
                launch_env["DOCKER_CONTEXT"] = "fixture"
            result = subprocess.run(
                ["bash", str(WATCHDOG)],
                env=launch_env,
                capture_output=True, text=True, timeout=10,
            )
            recorded = [json.loads(line) for line in calls.read_text().splitlines()] if calls.exists() else []
            requests = [entry[1:] for entry in recorded if entry[0] == "curl"]
            restarts = [entry[4] for entry in recorded if entry[:4] == ["docker", "--host", endpoint, "restart"]]
            return result, requests, restarts, recorded

    def test_remote_or_missing_docker_socket_refuses_before_compose_or_probe(self):
        for settings in ({"docker_host": "ssh://docker.example.test"},
                         {"docker_host": "unix:///missing/watchdog.sock"},
                         {"configured_context": True, "context_endpoint": "tcp://127.0.0.1:2375"}):
            with self.subTest(settings=settings):
                result, requests, restarts, recorded = self.run_watchdog(**settings)
                self.assertEqual(result.returncode, 1)
                self.assertIn("requires a local Unix Docker socket", result.stderr)
                self.assertEqual((requests, restarts), ([], []))
                self.assertTrue(all(call[:2] == ["docker", "context"] for call in recorded))

    def test_local_context_is_pinned_and_explicit_context_takes_precedence(self):
        for settings in ({"configured_context": True},
                         {"named_context": True, "docker_host": "ssh://docker.example.test"}):
            with self.subTest(settings=settings):
                result, requests, restarts, _ = self.run_watchdog(**settings)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertEqual(len(requests), 1)
                self.assertEqual(restarts, [])

    def test_healthy_uses_matching_loopback_family_without_restart(self):
        for binding, address in (("0.0.0.0:18080", "127.0.0.1"), ("[::]:18080", "[::1]")):
            with self.subTest(binding=binding):
                result, requests, restarts, _ = self.run_watchdog(binding=binding)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertEqual(requests[0][-1], f"http://{address}:18080/health")
                self.assertEqual(requests[0][0], "-q")
                self.assertEqual(restarts, [])

    def test_skips_unsupported_or_ambiguous_bindings_without_probing(self):
        for binding in ("192.0.2.10:18080", "127.0.0.1:65536", "127.0.0.1:0",
                        "127.0.0.1:18080\n[::1]:28080", ""):
            with self.subTest(binding=binding):
                result, requests, restarts, _ = self.run_watchdog(binding=binding, curl_exit=7)
                self.assertEqual(result.returncode, 1)
                self.assertEqual((requests, restarts), ([], []))

    def test_restarts_only_current_api_for_confirmed_liveness_failures(self):
        for settings in ({"http": "503"}, {"http": "000", "curl_exit": 7}):
            with self.subTest(settings=settings):
                result, requests, restarts, _ = self.run_watchdog(**settings)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertEqual(len(requests), 1)
                self.assertEqual(restarts, [API])

    def test_refuses_restart_on_unexpected_http_or_client_error(self):
        for settings in ({"http": "302"}, {"http": "401"}, {"http": "000", "curl_exit": 2}):
            with self.subTest(settings=settings):
                result, _, restarts, _ = self.run_watchdog(**settings)
                self.assertEqual(result.returncode, 1)
                self.assertEqual(restarts, [])

    def test_refuses_restart_when_the_original_api_is_gone(self):
        for change in ("replace_api", "stop_api"):
            with self.subTest(change=change):
                result, _, restarts, _ = self.run_watchdog(http="503", **{change: True})
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertEqual(restarts, [])

    def test_unhealthy_postgres_restarts_without_probing_api(self):
        result, requests, restarts, _ = self.run_watchdog(postgres="unhealthy")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(requests, [])
        self.assertEqual(restarts, [POSTGRES])
