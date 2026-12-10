#!/usr/bin/env python
"""Nối các call-site Dapper trong C# với node stored procedure trong graphify.

Vì sao cần script này:
  - Graphify không tạo node cho string literal, nên `"sp_TaoDonHang"` biến mất.
  - Build còn chủ động drop edge `calls`/`references` khác "họ" ngôn ngữ
    (.cs vs .sql), nên C# không bao giờ nối được sang tầng SQL.

Script bổ sung edge `executes` (không bị guard drop) từ method C# đang gọi
sang node `sp_*` trong `graph.json`. Chạy lại nhiều lần vẫn không nhân đôi edge.

Cách dùng:
    python tools/link_sql_edges.py
    python tools/link_sql_edges.py --graph graphify-out/graph.json --root .
"""

from __future__ import annotations

import argparse
import json
import re
from pathlib import Path

CALL_RX = re.compile(r'"(sp_[A-Za-z0-9_]+)"')
SP_NODE_RX = re.compile(r"^(sp_[A-Za-z0-9_]+)\(\)$")
CALL_CONTEXT_RX = re.compile(r"ExecuteAsync|QueryAsync|QueryFirst|QuerySingle|CommandDefinition")
LOC_RX = re.compile(r"^L(\d+)$")


def line_of(text: str, offset: int) -> int:
    return text.count("\n", 0, offset) + 1


def load_graph(path: Path) -> dict:
    return json.loads(path.read_text(encoding="utf-8"))


def method_index(nodes: list[dict]) -> dict[str, list[tuple[int, str, str]]]:
    """source_file -> [(line, node_id, label)] cho các node method."""
    out: dict[str, list[tuple[int, str, str]]] = {}
    for n in nodes:
        label = n.get("label") or ""
        if not n.get("_callable") or not label.endswith("()"):
            continue
        src = n.get("source_file")
        m = LOC_RX.match(str(n.get("source_location") or ""))
        if not src or not m:
            continue
        out.setdefault(src, []).append((int(m.group(1)), n["id"], label))
    for lst in out.values():
        lst.sort()
    return out


def sp_index(nodes: list[dict]) -> dict[str, str]:
    out: dict[str, str] = {}
    for n in nodes:
        m = SP_NODE_RX.match(n.get("label") or "")
        if m and str(n.get("source_file", "")).lower().endswith(".sql"):
            out[m.group(1).lower()] = n["id"]
    return out


def enclosing_method(methods: list[tuple[int, str, str]], call_line: int):
    chosen = None
    for line, nid, label in methods:
        if line > call_line:
            break
        chosen = (line, nid, label)
    return chosen


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--graph", default="graphify-out/graph.json")
    ap.add_argument("--root", default=".")
    args = ap.parse_args()

    root = Path(args.root).resolve()
    gpath = (root / args.graph).resolve()
    graph = load_graph(gpath)
    nodes = graph.get("nodes", [])
    links = graph.get("links", graph.get("edges", []))
    methods = method_index(nodes)
    sps = sp_index(nodes)

    existing = {
        (e.get("source"), e.get("target"), e.get("relation"))
        for e in links
    }
    added = 0
    calls = 0
    skipped_dup = 0
    missing_method = []
    missing_sp = []
    rows = []

    for path in sorted(root.rglob("*.cs")):
        rel = path.relative_to(root).as_posix()
        parts = rel.split("/")
        if any(p in ("bin", "obj", ".git", "graphify-out") for p in parts[:-1]):
            continue
        if rel.startswith("tools/"):
            continue
        text = path.read_text(encoding="utf-8", errors="replace")
        for m in CALL_RX.finditer(text):
            name = m.group(1)
            start = m.start()
            ctx = text[max(0, start - 220): start + 220]
            if not CALL_CONTEXT_RX.search(ctx):
                continue
            calls += 1
            call_line = line_of(text, start)
            found = enclosing_method(methods.get(rel, []), call_line)
            sp_id = sps.get(name.lower())
            if not found:
                missing_method.append((rel, call_line, name))
                continue
            if not sp_id:
                missing_sp.append((rel, call_line, name))
                continue
            src_id, src_label = found[1], found[2]
            key = (src_id, sp_id, "executes")
            if key in existing:
                skipped_dup += 1
                rows.append((rel, call_line, name, src_label, "đã có"))
                continue
            links.append({
                "source": src_id,
                "target": sp_id,
                "relation": "executes",
                "_origin": "linker",
                "confidence": "EXTRACTED",
                "confidence_score": 1.0,
                "context": "stored_procedure",
                "metadata": {"sp": name},
                "source_file": rel,
                "source_location": f"L{call_line}",
                "weight": 1.0,
            })
            existing.add(key)
            added += 1
            rows.append((rel, call_line, name, src_label, "thêm"))

    graph["links"] = links
    # giữ nguyên định dạng gọn như graphify
    gpath.write_text(
        json.dumps(graph, ensure_ascii=False, separators=(",", ":")),
        encoding="utf-8",
    )

    print(f"Graph : {gpath}")
    print(f"Call-site Dapper: {calls}")
    print(f"Edge thêm mới   : {added}")
    print(f"Edge đã có      : {skipped_dup}")
    if missing_method:
        print("Thiếu method cha:")
        for x in missing_method:
            print("   ", x)
    if missing_sp:
        print("Thiếu node SP:")
        for x in missing_sp:
            print("   ", x)
    print("\nChi tiết:")
    for rel, line, name, label, status in rows:
        print(f"  [{status:6}] {rel}:{line}  {label} -> {name}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
