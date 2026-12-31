"""Build SAKER from the licensed M110 by D_U (CC BY 4.0, Assets/CREDITS.txt)."""
import json
from pathlib import Path
import struct

weapons = Path(__file__).resolve().parents[1] / "Assets/Models/Weapons"
raw = (weapons / "fp_m110.glb").read_bytes()
size, = struct.unpack_from("<I", raw, 12)
model = json.loads(raw[20:20 + size])
binary = bytearray(raw[28 + size:])

# Extend only the forward suppressor section, leaving the bipod and hand sockets in place.
body = next(mesh for mesh in model["meshes"] if mesh["name"] == "m110_body_gun")
positions = model["accessors"][body["primitives"][0]["attributes"]["POSITION"]]
view = model["bufferViews"][positions["bufferView"]]
assert positions["componentType"] == 5126 and positions["type"] == "VEC3"
start = view["byteOffset"] + positions.get("byteOffset", 0)
stride = view.get("byteStride", 12)
length = 0.22
for i in range(positions["count"]):
    address = start + i * stride
    x, y, z = struct.unpack_from("<fff", binary, address)
    if z < -0.99:
        struct.pack_into("<fff", binary, address, x * 1.14, 0.118 + (y - 0.118) * 1.14, z - length)
positions["min"][2] -= length
for node in model["nodes"]:
    if node["name"] in ("Muzzle", "MuzzleSocket"):
        node["translation"][2] -= length
finish = next(m for m in model["materials"] if m["name"] == "gun_m110")
finish["pbrMetallicRoughness"]["baseColorFactor"] = [0.32, 0.41, 0.39, 1]
model["asset"]["copyright"] = "M110 by D_U, CC BY 4.0. Modified suppressor and finish for Dustline. See CREDITS.txt."
header = json.dumps(model, separators=(",", ":")).encode()
header += b" " * (-len(header) % 4)
with (weapons / "fp_saker.glb").open("wb") as output:
    output.write(struct.pack("<4sIIII", b"glTF", 2, 28 + len(header) + len(binary), len(header), 0x4E4F534A))
    output.write(header)
    output.write(struct.pack("<I4s", len(binary), b"BIN\0"))
    output.write(binary)
