// Asks for /devices/list, then for /battery/<id>/state of each device.
#include "ghub.h"
#include "json_read.h"

#include <windows.h>
#include <winhttp.h>

#include <cwctype>
#include <memory>

namespace {

struct Closer { void operator()(void* h) const { if (h) WinHttpCloseHandle(h); } };
using Handle = std::unique_ptr<void, Closer>;

std::wstring Wide(const std::string& s) {
    int n = MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), nullptr, 0);
    std::wstring w(n, 0);
    MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), &w[0], n);
    return w;
}

// Sends a GET and returns the payload of the answer for that path.
bool Get(HINTERNET ws, const std::string& path, Json& reply, ULONGLONG end) {
    std::string req = "{\"msgId\":\"\",\"verb\":\"GET\",\"path\":\"" + path + "\"}";
    if (WinHttpWebSocketSend(ws, WINHTTP_WEB_SOCKET_UTF8_MESSAGE_BUFFER_TYPE, (void*)req.data(), (DWORD)req.size()) != NO_ERROR) return false;
    std::string text;
    while (GetTickCount64() < end) {
        char buf[8192];
        DWORD got = 0;
        WINHTTP_WEB_SOCKET_BUFFER_TYPE type;
        if (WinHttpWebSocketReceive(ws, buf, sizeof(buf), &got, &type) != NO_ERROR || type == WINHTTP_WEB_SOCKET_CLOSE_BUFFER_TYPE) return false;
        text.append(buf, got);
        if (text.size() > (4u << 20)) return false;
        if (type != WINHTTP_WEB_SOCKET_UTF8_MESSAGE_BUFFER_TYPE && type != WINHTTP_WEB_SOCKET_BINARY_MESSAGE_BUFFER_TYPE) continue;
        Json msg;
        JsonParser ps{ text.data(), text.data() + text.size() };
        bool ok = ps.parse(msg) && msg.type == Json::Obj;
        text.clear();
        if (!ok || msg.text("path") != path) continue;  // G HUB also sends events of its own
        const Json* payload = msg.get("payload");
        if (!payload || payload->type != Json::Obj) return false;
        reply = *payload;
        return true;
    }
    return false;
}

}  // namespace

std::vector<GHubDevice> ReadGHub(std::wstring& error) {
    std::vector<GHubDevice> out;
    error = L"G HUB is not running or does not answer";
    const ULONGLONG end = GetTickCount64() + 4000;
    Handle session(WinHttpOpen(L"Never60Hz", WINHTTP_ACCESS_TYPE_NO_PROXY, WINHTTP_NO_PROXY_NAME, WINHTTP_NO_PROXY_BYPASS, 0));
    if (!session) return out;
    WinHttpSetTimeouts(session.get(), 1000, 1000, 1500, 1500);
    Handle conn(WinHttpConnect(session.get(), L"localhost", 9010, 0));
    Handle request(conn ? WinHttpOpenRequest(conn.get(), L"GET", L"/", nullptr, WINHTTP_NO_REFERER, WINHTTP_DEFAULT_ACCEPT_TYPES, 0) : nullptr);
    if (!request || !WinHttpSetOption(request.get(), WINHTTP_OPTION_UPGRADE_TO_WEB_SOCKET, nullptr, 0)) return out;
    if (!WinHttpSendRequest(request.get(), L"Origin: file://\r\nSec-WebSocket-Protocol: json\r\n", (DWORD)-1, nullptr, 0, 0, 0) ||
        !WinHttpReceiveResponse(request.get(), nullptr)) return out;
    Handle ws(WinHttpWebSocketCompleteUpgrade(request.get(), 0));
    if (!ws) return out;
    Json list;
    if (!Get(ws.get(), "/devices/list", list, end)) return out;
    const Json* infos = list.get("deviceInfos");
    if (!infos || infos->type != Json::Arr) { error = L"G HUB returned no devices"; return out; }
    error.clear();
    for (const Json& d : infos->arr) {
        const Json* caps = d.get("capabilities");
        if (!caps || !caps->truthy("hasBatteryStatus")) continue;
        std::wstring type = Wide(d.text("deviceType"));
        for (auto& ch : type) ch = (wchar_t)towlower(ch);
        if (type != L"mouse" && type != L"headset") continue;
        std::string id = d.text("id");
        // The id goes into the next request: G HUB's are short plain words such as "dev00000001".
        if (id.empty() || id.size() > 64 || id.find_first_of("\"\\/ \r\n") != std::string::npos) continue;
        GHubDevice g;
        g.id = Wide(id);
        std::string name = d.text("extendedDisplayName");
        g.name = Wide(name.empty() ? d.text("displayName") : name);
        g.headset = type == L"headset";
        Json st;
        if (!Get(ws.get(), "/battery/" + id + "/state", st, end)) continue;
        const Json* pct = st.get("percentage");
        if (!pct || pct->type != Json::Num || pct->num < 0 || pct->num > 100) continue;
        g.percent = (int)pct->num;
        g.charging = st.truthy("charging");
        out.push_back(g);
    }
    WinHttpWebSocketClose(ws.get(), WINHTTP_WEB_SOCKET_SUCCESS_CLOSE_STATUS, nullptr, 0);
    return out;
}
