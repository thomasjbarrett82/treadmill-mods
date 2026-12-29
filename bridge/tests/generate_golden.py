"""Generates golden.json from the reference Python implementation (Python 3.11).

Usage: python tests/generate_golden.py PATH_TO_REFERENCE_PROJECT
"""

import importlib.util
import json
import sys
import types
from pathlib import Path

# The encoders only need pydantic to validate FtmsRanges; a stub avoids installing it.
stub = types.ModuleType("pydantic")


class BaseModel:
    def __init__(self, **values):
        for name in type(self).__annotations__:
            setattr(self, name, values.get(name, getattr(type(self), name)))


stub.BaseModel = BaseModel
stub.Field = lambda default=None, **_: default
stub.model_validator = lambda **_: lambda function: function
sys.modules["pydantic"] = stub


def load(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    sys.modules[name] = module
    spec.loader.exec_module(module)
    return module


root = Path(sys.argv[1]) / "ifit"
p = load("protocol", root / "client" / "protocol.py")
f = load("ftms", root / "ftms" / "_ftms.py")

golden = {}
golden["characteristics"] = [
    {"name": c.name, "id": c.id, "readOnly": c.read_only, "size": c.converter.size,
     "decoded": json.loads(json.dumps(c.converter.from_buffer(bytes([1] * 45), 0)))}
    for c in p.CHARACTERISTICS.values()
]

golden["requests"] = []
for command in p.Command:
    for size in (0, 1, 2, 9, 10, 11, 28, 36, 60):
        payload = bytes((i * 37 + size) & 0xFF for i in range(size))
        for equipment in p.SportsEquipment:
            request = p.build_request(equipment, command, payload)
            golden["requests"].append({
                "equipment": int(equipment), "command": int(command), "payload": payload.hex(),
                "request": request.hex(), "messages": [m.hex() for m in p.build_write_messages(request)],
            })

info = p.EquipmentInformation(p.SportsEquipment.TREADMILL, dict(p.CHARACTERISTICS_BY_ID))
golden["payloads"] = []
for writes, reads in [
    ({}, ["Kph"]), ({}, ["Kph", "CurrentKph", "CurrentIncline", "Pulse", "Mode"]),
    ({}, ["MaxIncline", "MinIncline", "MaxKph", "MinKph", "MaxPulse", "Metric"]),
    ({"Kph": 10.0}, []), ({"Incline": 3.5, "Kph": 8.0}, []), ({"Mode": 2, "Kph": 4, "Incline": 0}, ["PausedTime"]),
    ({"Metric": 1, "Volume": 7, "X5": 123456789}, ["Kph", "Unknown108"]),
]:
    write_values = [p.WriteValue(p.CHARACTERISTICS[k], v) for k, v in writes.items()]
    payload = (p.get_bitmap(info, write_values) + (p.get_write_values(write_values) or b"")
               + p.get_bitmap(info, [p.CHARACTERISTICS[r] for r in reads]))
    golden["payloads"].append({"writes": writes, "reads": reads, "payload": payload.hex()})

numbers = [0, 0.04, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 3.35, 5.1, 7.77, 12, 19.31, 22, 700]
golden["treadmill"] = [
    {"speed": s, "incline": i, "distance": d, "heartRate": h,
     "value": f.encode_treadmill_data(speed_kph=s, incline_percent=i, distance_m=d, heart_rate_bpm=h).hex()}
    for s in [None, *numbers] for i in [None, -3.5, *numbers] for d, h in [(None, None), (0, None), (1234567, 150), (2e7, 300)]
]
golden["targets"] = [
    {"value": n, "speed": f.encode_status_target_speed_changed(n).hex(),
     "incline": f.encode_status_target_incline_changed(n).hex()}
    for n in numbers
]
golden["ranges"] = []
for values in [(0, 0, 0, 0, 0.1, 0.5), (0.8, 19.3, -3, 15, 0.1, 0.5), (1.6, 700, 0, 12.5, 0.001, 1)]:
    keys = ("min_kph", "max_kph", "min_incline", "max_incline", "speed_increment", "incline_increment")
    ranges = f.FtmsRanges(**dict(zip(keys, values)))
    golden["ranges"].append({
        "values": values, "speed": f.encode_supported_speed_range(ranges).hex(),
        "incline": f.encode_supported_incline_range(ranges).hex(),
    })
golden["feature"] = f.encode_fitness_machine_feature(supports_heart_rate=False).hex()
golden["featureAll"] = f.encode_fitness_machine_feature().hex()

Path(__file__).with_name("IFit.Tests").joinpath("golden.json").write_text(json.dumps(golden, indent=1) + "\n")
