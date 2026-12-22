# Checks the lines the simulated run printed (see fake_hid.cpp).
import json, sys
L = [json.loads(x) for x in open(sys.argv[1], encoding="utf-8") if x.strip()]
assert len(L) >= 3, len(L)
d = [{x["kind"]: x for x in l["devices"]} for l in L]
assert all(set(x) == {"key","name","kind","connection","percent","charging","status","readAt","diagnostic"} for l in L for x in l["devices"])
m = d[0]["mouse"]; h = d[0]["headset"]
assert (m["name"], m["percent"], m["status"], m["connection"]) == ("Logitech PRO 2 LIGHTSPEED", 87, "ok", "wireless"), m
assert (h["percent"], h["status"]) == (55, "ok"), h
a = d[1]["mouse"]
assert (a["percent"], a["status"], a["readAt"], a["key"]) == (87, "asleep", m["readAt"], m["key"]), a
assert d[1]["headset"]["status"] == "ok"
assert "headset" not in d[2] and d[2]["mouse"]["status"] == "asleep", d[2]
