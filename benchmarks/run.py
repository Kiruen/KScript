"""Reproduce the KScript Windows baseline. Python standard library only."""

import argparse
import ctypes
import json
import os
import platform
import random
import shutil
import statistics
import subprocess
import sys
import tempfile
import threading
import time
import urllib.request
from ctypes import wintypes
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
CLI = ROOT / "KScript.Cli/bin/Release/net10.0-windows/kscript.dll"
HOST = HERE / "Host/bin/Release/net10.0-windows/KScript.Benchmarks.dll"
WORKLOADS = json.loads((HERE / "workloads.json").read_text())


def python_worker(path, expected, count, sample_ms):
    scope = {}
    exec(compile(Path(path).read_bytes(), path, "exec"), scope)
    workload = scope["workload"]
    expected, count, target = int(expected), int(count), int(sample_ms) * 1_000_000

    def batch(budget):
        iterations = elapsed = 0
        start = time.perf_counter_ns()
        while elapsed < budget:
            if workload() != expected:
                raise RuntimeError(f"Workload checksum mismatch: {path}")
            iterations += 1
            elapsed = time.perf_counter_ns() - start
        return {"ns": elapsed / iterations, "iterations": iterations}

    batch(target * 4)
    print(json.dumps({"samples": [batch(target) for _ in range(count)]}), flush=True)
    sys.stdin.readline()


class ProcessMemory(ctypes.Structure):
    _fields_ = [
        ("cb", wintypes.DWORD), ("PageFaultCount", wintypes.DWORD),
        *((field, ctypes.c_size_t) for field in (
            "PeakWorkingSetSize", "WorkingSetSize", "QuotaPeakPagedPoolUsage",
            "QuotaPagedPoolUsage", "QuotaPeakNonPagedPoolUsage", "QuotaNonPagedPoolUsage",
            "PagefileUsage", "PeakPagefileUsage")),
    ]


def peak_working_set(process):
    memory = ProcessMemory()
    memory.cb = ctypes.sizeof(memory)
    query = ctypes.WinDLL("psapi", use_last_error=True).GetProcessMemoryInfo
    query.argtypes = wintypes.HANDLE, ctypes.POINTER(ProcessMemory), wintypes.DWORD
    query.restype = wintypes.BOOL
    if not query(int(process._handle), ctypes.byref(memory), memory.cb):
        raise ctypes.WinError(ctypes.get_last_error())
    return memory.PeakWorkingSetSize


def worker(command):
    with subprocess.Popen(list(map(str, command)), stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                          stderr=subprocess.PIPE, text=True, encoding="utf-8") as process:
        watchdog = threading.Timer(35, process.kill)
        watchdog.start()
        try:
            line = process.stdout.readline()
            if not line:
                raise RuntimeError(f"Worker failed: {command}\n{process.stderr.read()}")
            payload = json.loads(line)
            payload["peakWorkingSetBytes"] = peak_working_set(process)
            process.stdin.close()
            if process.wait(timeout=3) != 0:
                raise RuntimeError(process.stderr.read())
            return payload
        finally:
            watchdog.cancel()
            if process.poll() is None:
                process.kill()


def run_cold(commands, runs):
    output = {key: [] for key in commands}
    generator = random.Random(7412)
    for _ in range(runs):
        names = list(commands)
        generator.shuffle(names)
        for name in names:
            start = time.perf_counter_ns()
            result = subprocess.run(commands[name], capture_output=True, text=True,
                                    encoding="utf-8", check=True, timeout=10)
            elapsed = time.perf_counter_ns() - start
            if result.stdout.strip() != "42":
                raise RuntimeError(f"Startup checksum mismatch: {name} {result.stdout!r}")
            output[name].append(elapsed)
    return output


def make_frontend_source(lines):
    return "\n".join(["var total=0"] + ["total+=1"] * (lines-2) + ["total"])


def measure_ide(base, runs):
    client = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    routes = {
        "inspect-example": ("inspect", {"source": (ROOT / "examples/nested-syntax.ks").read_text()}),
        "inspect-500-lines": ("inspect", {"source": make_frontend_source(500)}),
        "run-ast": ("run", {"source": "print(42)", "engine": "ast"}),
        "run-vm": ("run", {"source": "print(42)", "engine": "vm"}),
        "debug-start": ("debug", {"action": "start", "source": "var a=40\na+2"}),
        "debug-step": ("debug", {"action": "step"}),
    }
    result = {key: [] for key in routes}
    generator = random.Random(7414)

    def call(route, body):
        request = urllib.request.Request(f"{base.rstrip('/')}/api/{route}", data=json.dumps(body).encode(),
            headers={"X-KsIDE": "local", "Content-Type": "application/json"})
        start = time.perf_counter_ns()
        with client.open(request, timeout=8) as response:
            raw = response.read()
        return json.loads(raw), time.perf_counter_ns() - start

    for index in range(runs + 2):
        names = list(routes)
        generator.shuffle(names)
        for name in names:
            route, body = routes[name]
            if name == "debug-step":
                init, _ = call("debug", routes["debug-start"][1])
                body = {**body, "session": init["session"]}
            reply, elapsed = call(route, body)
            if reply.get("problem") or (route == "run" and reply["output"].strip() != "42"):
                raise RuntimeError(f"Unexpected IDE response: {name}: {reply}")
            if route == "inspect" and not reply["bytecode"]:
                raise RuntimeError(f"Missing bytecode: {name}")
            if name == "debug-step" and reply["snapshot"]["steps"] != 1:
                raise RuntimeError("Debug step did not execute exactly one instruction.")
            if route == "debug":
                call("debug", {"action": "stop", "session": reply["session"]})
            if index >= 2:
                result[name].append(elapsed)
    return result


def executable(command):
    path = shutil.which(command)
    if not path:
        raise FileNotFoundError(command)
    return path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--node", default="node")
    parser.add_argument("--lua")
    parser.add_argument("--ide", help="URL of a dedicated local KsIDE instance")
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--runs", type=int, default=5)
    parser.add_argument("--samples", type=int, default=5)
    parser.add_argument("--sample-ms", type=int, default=70)
    parser.add_argument("--cold-runs", type=int, default=20)
    parser.add_argument("--ide-runs", type=int, default=20)
    args = parser.parse_args()
    if min(args.runs, args.samples, args.sample_ms, args.cold_runs, args.ide_runs) < 1:
        parser.error("Run, sample and time settings must be positive.")
    if sys.platform != "win32" or not CLI.is_file() or not HOST.is_file():
        parser.error("Build the benchmarks/Host and KScript.Cli projects in Release on Windows first.")
    dotnet, node = executable(args.dotnet), executable(args.node)
    lua = executable(args.lua) if args.lua else None
    launcher = {
        "ast": ([dotnet, HOST, "ast"], "ks"),
        "vm": ([dotnet, HOST, "vm"], "ks"),
        "python": ([sys.executable, __file__, "--worker"], "py"),
        "node": ([node, HERE / "worker.js"], "js"),
    }
    if lua:
        launcher["lua"] = ([lua, HERE / "worker.lua"], "lua")

    def version(command):
        return subprocess.check_output(command, cwd=ROOT, encoding="utf-8",
                                       stderr=subprocess.STDOUT, timeout=10).strip()

    def cpu_name():
        return os.environ.get("PROCESSOR_IDENTIFIER", "unknown")

    result = {
        "environment": {
            "targetCommit": version(["git", "rev-parse", "HEAD"]),
            "platform": platform.platform(), "cpuIdentifier": cpu_name(),
            "logicalCpus": os.cpu_count(), "dotnetSdk": version([dotnet, "--version"]),
            "dotnetRuntimes": [line.split(" [", 1)[0] for line in version([dotnet, "--list-runtimes"]).splitlines()],
            "python": platform.python_version(), "node": version([node, "--version"]),
            "v8": version([node, "-p", "process.versions.v8"]),
            "lua": version([lua, "-v"]) if lua else None,
        },
        "settings": {
            "runs": args.runs, "samplesPerRun": args.samples, "sampleMs": args.sample_ms,
            "warmupMs": args.sample_ms * 4, "coldRuns": args.cold_runs, "ideRuns": args.ide_runs,
            "scheduleSeed": 7411,
        },
        "checksums": WORKLOADS,
        "execution": {name: {engine: [] for engine in launcher} for name in WORKLOADS},
    }
    generator = random.Random(7411)
    for run_index in range(args.runs):
        jobs = [(name, engine) for name in WORKLOADS for engine in launcher]
        generator.shuffle(jobs)
        for name, engine in jobs:
            command, extension = launcher[engine]
            data = worker([*command, HERE / "cases" / f"{name}.{extension}",
                           WORKLOADS[name], args.samples, args.sample_ms])
            result["execution"][name][engine].append(data)
        print(f"Execution process round {run_index + 1}/{args.runs}", flush=True)

    cold = {
        "ast": [dotnet, str(CLI), "-e", "print(42)"],
        "vm": [dotnet, str(CLI), "--engine", "vm", "-e", "print(42)"],
        "python": [sys.executable, "-c", "print(42)"],
        "node": [node, "-e", "console.log(42)"],
    }
    if lua:
        cold["lua"] = [lua, "-e", "print(42)"]
    result["startupNs"] = run_cold(cold, args.cold_runs)
    print("Fresh-process startup measured", flush=True)
    result["frontend"] = {}
    with tempfile.TemporaryDirectory(prefix="kscript-bench-") as temp:
        for lines in (12, 250, 1000):
            path = Path(temp) / "frontend.ks"
            path.write_text(make_frontend_source(lines), encoding="utf-8")
            groups = {mode: [] for mode in ("parse", "compile")}
            for index in range(args.runs):
                for mode in (("parse", "compile") if index % 2 == 0 else ("compile", "parse")):
                    groups[mode].append(worker([dotnet, HOST, mode, path, 1, args.samples, args.sample_ms]))
            result["frontend"][str(lines)] = groups
    if args.ide:
        result["ideNs"] = measure_ide(args.ide, args.ide_runs)
    args.out.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(f"Wrote {args.out}")
    for name, data in result["execution"].items():
        print(name, *(f"{key}={statistics.median(s['ns'] for batch in values for s in batch['samples']) / 1e6:.4f}ms"
                      for key, values in data.items()))


if __name__ == "__main__":
    if len(sys.argv) > 1 and sys.argv[1] == "--worker":
        python_worker(*sys.argv[2:])
    else:
        main()
