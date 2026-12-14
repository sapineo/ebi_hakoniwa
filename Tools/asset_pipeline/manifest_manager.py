"""Manifest and cache management for Ebi Hakoniwa pixel-art assets."""

from __future__ import annotations

import hashlib
import json
import os
from datetime import datetime, timezone
from typing import Any, Dict, List, Optional


PROJECT_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
MASTER_MANIFEST_PATH = os.path.join(PROJECT_ROOT, "ArtSource", "asset_manifest.json")
RUNTIME_MANIFEST_PATH = os.path.join(
    PROJECT_ROOT, "Assets", "Resources", "Data", "asset_manifest.json"
)


def compute_params_hash(params: Dict[str, Any]) -> str:
    payload = json.dumps(params, sort_keys=True, ensure_ascii=False)
    return hashlib.sha256(payload.encode("utf-8")).hexdigest()[:16]


def load_manifest(path: str = MASTER_MANIFEST_PATH) -> Dict[str, Any]:
    if os.path.exists(path):
        with open(path, "r", encoding="utf-8") as f:
            return json.load(f)
    return {
        "schema_version": 1,
        "updated_at": datetime.now(timezone.utc).isoformat(),
        "assets": [],
    }


def find_cached_entry(
    manifest: Dict[str, Any], logical_asset_id: str, params_hash: str
) -> Optional[Dict[str, Any]]:
    for entry in manifest.get("assets", []):
        if (
            entry.get("logical_asset_id") == logical_asset_id
            and entry.get("params_hash") == params_hash
            and entry.get("adoption_status") in ("adopted", "provisional_placeholder")
        ):
            rel = entry.get("file_path", "")
            full = os.path.join(PROJECT_ROOT, rel.replace("/", os.sep))
            if os.path.exists(full):
                return entry
    return None


def upsert_entry(manifest: Dict[str, Any], entry: Dict[str, Any]) -> None:
    assets: List[Dict[str, Any]] = manifest.setdefault("assets", [])
    lid = entry["logical_asset_id"]
    for i, existing in enumerate(assets):
        if existing.get("logical_asset_id") == lid:
            assets[i] = entry
            return
    assets.append(entry)


def save_manifests(manifest: Dict[str, Any]) -> None:
    manifest["updated_at"] = datetime.now(timezone.utc).isoformat()
    os.makedirs(os.path.dirname(MASTER_MANIFEST_PATH), exist_ok=True)
    os.makedirs(os.path.dirname(RUNTIME_MANIFEST_PATH), exist_ok=True)

    with open(MASTER_MANIFEST_PATH, "w", encoding="utf-8") as f:
        json.dump(manifest, f, ensure_ascii=False, indent=2)

    runtime_entries = []
    for a in manifest.get("assets", []):
        file_path = a.get("file_path", "").replace("\\", "/")
        res_path = ""
        if file_path.startswith("Assets/Resources/"):
            res_path = file_path[len("Assets/Resources/") :]
            if res_path.lower().endswith(".png"):
                res_path = res_path[:-4]
        runtime_entries.append(
            {
                "logical_asset_id": a.get("logical_asset_id", ""),
                "resource_path": res_path,
                "category": a.get("category", ""),
                "direction": a.get("direction", ""),
                "motion": a.get("motion", ""),
                "frame_count": int(a.get("frame_count", 1)),
                "frame_width": int(a.get("frame_width", 64)),
                "frame_height": int(a.get("frame_height", 64)),
                "pivot_x": float(a.get("pivot", {}).get("x", 0.5)),
                "pivot_y": float(a.get("pivot", {}).get("y", 0.5)),
                "is_pixellab_generated": bool(a.get("is_pixellab_generated", False)),
                "adoption_status": a.get("adoption_status", "provisional_placeholder"),
                "generator_tool": a.get("generator_tool", ""),
            }
        )

    runtime_payload = {
        "schema_version": manifest.get("schema_version", 1),
        "updated_at": manifest["updated_at"],
        "has_only_placeholders": not any(
            e["is_pixellab_generated"] for e in runtime_entries
        ),
        "entries": runtime_entries,
    }
    with open(RUNTIME_MANIFEST_PATH, "w", encoding="utf-8") as f:
        json.dump(runtime_payload, f, ensure_ascii=False, indent=2)
