"""Settings, read from a TOML file."""

from __future__ import annotations

import tomllib
from dataclasses import dataclass, field, fields
from pathlib import Path

PANIC_KEYS = {"end": 0x23, "pause": 0x13, "f8": 0x77, "f9": 0x78, "f10": 0x79, "f12": 0x7B}


@dataclass
class PadConfig:
    stick: list[list[float]] = field(
        default_factory=lambda: [[0.22, 0.35], [1.79, 0.55], [1.83, 0.8], [3.5, 1.0]]
    )
    jog_mph: float = 4.1
    sprint_mph: float = 8.0


@dataclass
class KeysConfig:
    jog_mph: float = 4.1
    sprint_mph: float = 8.0
    forward: str = "w"
    sprint: str = "shiftleft"


@dataclass
class InclineConfig:
    enabled: bool = False
    activation_code: str = field(default="", repr=False)
    min_pct: float = 0.0
    max_pct: float = 10.0
    reset_pct: float = 0.0


@dataclass
class Config:
    address: str = ""
    ema_s: float = 1.0
    stale_s: float = 2.0
    read_timeout_s: float = 3.0
    panic_key: str = "end"
    port: int = 47800
    pad: PadConfig = field(default_factory=PadConfig)
    keys: KeysConfig = field(default_factory=KeysConfig)
    incline: InclineConfig = field(default_factory=InclineConfig)


def _build(cls: type, data: dict, where: str):
    unknown = data.keys() - {f.name for f in fields(cls)}
    if unknown:
        raise ValueError(f"unknown setting in {where}: {', '.join(sorted(unknown))}")
    return cls(**data)


def parse(data: dict) -> Config:
    data = dict(data)
    data["pad"] = _build(PadConfig, data.get("pad", {}), "[pad]")
    data["keys"] = _build(KeysConfig, data.get("keys", {}), "[keys]")
    data["incline"] = _build(InclineConfig, data.get("incline", {}), "[incline]")
    config = _build(Config, data, "the config file")

    if config.panic_key not in PANIC_KEYS:
        raise ValueError(f"panic_key must be one of: {', '.join(PANIC_KEYS)}")
    if config.ema_s < 0 or config.stale_s <= 0 or config.read_timeout_s <= 0:
        raise ValueError("ema_s must not be negative; stale_s and read_timeout_s must be above 0")
    if not 1 <= config.port <= 65535:
        raise ValueError("port must be from 1 to 65535")
    table = config.pad.stick
    if not table or any(len(p) != 2 or not 0 <= p[1] <= 1 for p in table):
        raise ValueError("pad.stick must be a list of [speed, push] pairs, with push from 0 to 1")
    if any(b[0] <= a[0] for a, b in zip(table, table[1:])):
        raise ValueError("pad.stick speeds must increase")
    for name, mode in (("pad", config.pad), ("keys", config.keys)):
        if not 0 < mode.jog_mph < mode.sprint_mph:
            raise ValueError(f"{name}.jog_mph must be above 0 and below {name}.sprint_mph")
    incline = config.incline
    if not isinstance(incline.enabled, bool):
        raise ValueError("incline.enabled must be true or false")
    if not 0 <= incline.min_pct <= incline.reset_pct <= incline.max_pct <= 15:
        raise ValueError("incline limits must be: 0 <= min_pct <= reset_pct <= max_pct <= 15")
    if incline.enabled:
        try:
            valid = len(bytes.fromhex(incline.activation_code)) > 0
        except (TypeError, ValueError):
            valid = False
        if not valid:
            raise ValueError("incline.enabled needs incline.activation_code (from `ifit activate`)")
    return config


def load(path: Path) -> Config:
    with path.open("rb") as file:
        return parse(tomllib.load(file))
