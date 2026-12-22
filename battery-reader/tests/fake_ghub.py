# A stand-in for G HUB's local WebSocket, for ghub_test.
import base64, hashlib, json, socket, struct, sys
srv = socket.create_server(("127.0.0.1", 9010)); srv.settimeout(50)
c, _ = srv.accept(); c.settimeout(20)
head = b""
while b"\r\n\r\n" not in head: head += c.recv(4096)
h = {l.split(":", 1)[0].lower(): l.split(":", 1)[1].strip() for l in head.decode().split("\r\n")[1:] if ":" in l}
assert h["sec-websocket-protocol"] == "json" and h["origin"] == "file://", h
acc = base64.b64encode(hashlib.sha1((h["sec-websocket-key"] + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11").encode()).digest()).decode()
c.sendall(f"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {acc}\r\nSec-WebSocket-Protocol: json\r\n\r\n".encode())
def take(n):
    b = b""
    while len(b) < n:
        x = c.recv(n - len(b))
        if not x: sys.exit(0)
        b += x
    return b
def send(o):
    d = json.dumps(o).encode()
    c.sendall(b"\x81" + (bytes([len(d)]) if len(d) < 126 else b"\x7e" + struct.pack(">H", len(d))) + d)
def dev(i, n, t, b): return {"id": i, "extendedDisplayName": n, "deviceType": t, "capabilities": {"hasBatteryStatus": b}}
send({"path": "/some/event", "payload": {}})
while True:
    op, ln = take(2); ln &= 127
    if ln == 126: ln = struct.unpack(">H", take(2))[0]
    m = take(4); d = bytes(x ^ m[i % 4] for i, x in enumerate(take(ln)))
    if op & 15 == 8: c.sendall(b"\x88\x02\x03\xe8"); break
    p = json.loads(d)["path"]
    if p == "/devices/list":
        send({"path": p, "payload": {"deviceInfos": [dev("dev1", "PRO 2 LIGHTSPEED", "MOUSE", True), dev("dev2", "G PRO X", "HEADSET", True),
             dev("dev3", "G915", "KEYBOARD", True), dev("dev4", "G502", "MOUSE", False), dev("dev5", "Asleep", "MOUSE", True)], "pad": "x" * 9000}})
    elif p == "/battery/dev1/state": send({"path": "/other"}); send({"path": p, "payload": {"percentage": 64, "charging": True}})
    elif p == "/battery/dev2/state": send({"path": p, "payload": {"percentage": 12, "charging": False}})
    else: send({"path": p, "payload": {}})
