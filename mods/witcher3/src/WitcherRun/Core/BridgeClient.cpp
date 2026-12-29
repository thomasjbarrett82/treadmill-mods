#include "Core/BridgeClient.h"

#include <WinSock2.h>
#include <WS2tcpip.h>

namespace WitcherRun
{
    static constexpr auto Retry = std::chrono::seconds(1);
    static constexpr size_t MaxLine = 65536;

    BridgeClient::BridgeClient(int port) : port(port), socket(INVALID_SOCKET)
    {
        WSADATA data;
        WSAStartup(MAKEWORD(2, 2), &data);
        thread = std::thread([this] { Run(); });
    }

    BridgeClient::~BridgeClient()
    {
        {
            std::lock_guard lock(gate);
            stop = true;
            if (socket != INVALID_SOCKET) shutdown(socket, SD_BOTH); // unblocks a waiting read
        }
        wake.notify_all();
        thread.join();
        WSACleanup();
    }

    std::optional<Telemetry> BridgeClient::Current() const
    {
        std::lock_guard lock(gate);
        return connected && latest && !latest->stale && age.Seconds() < StaleS ? latest : std::nullopt;
    }

    std::optional<Telemetry> BridgeClient::Latest() const
    {
        std::lock_guard lock(gate);
        return connected ? latest : std::nullopt;
    }

    std::string BridgeClient::TreadmillStatus() const
    {
        auto data = Latest();
        return data ? data->status : "";
    }

    std::optional<std::string> BridgeClient::TakeNotice()
    {
        std::lock_guard lock(gate);
        if (notices.empty()) return std::nullopt;
        auto text = std::move(notices.front());
        notices.pop();
        return text;
    }

    bool BridgeClient::Send(const std::string& message)
    {
        std::lock_guard lock(gate);
        if (!connected || socket == INVALID_SOCKET) return false;
        std::string line = message + "\n";
        for (size_t sent = 0; sent < line.size();)
        {
            int count = send(socket, line.data() + sent, int(line.size() - sent), 0);
            if (count <= 0)
            {
                shutdown(socket, SD_BOTH); // half a line may have gone out: begin again
                return false;
            }
            sent += size_t(count);
        }
        return true;
    }

    void BridgeClient::Run()
    {
        while (true)
        {
            SOCKET s = ::socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
            {
                std::lock_guard lock(gate);
                if (stop) { if (s != INVALID_SOCKET) closesocket(s); return; }
                socket = s;
            }
            if (s != INVALID_SOCKET)
            {
                DWORD receive = DWORD(StaleS * 1000), send = 200, on = 1;
                setsockopt(s, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<char*>(&receive), sizeof receive);
                setsockopt(s, SOL_SOCKET, SO_SNDTIMEO, reinterpret_cast<char*>(&send), sizeof send);
                setsockopt(s, IPPROTO_TCP, TCP_NODELAY, reinterpret_cast<char*>(&on), sizeof on);
                sockaddr_in to{};
                to.sin_family = AF_INET;
                to.sin_port = htons(u_short(port));
                inet_pton(AF_INET, "127.0.0.1", &to.sin_addr);
                if (connect(s, reinterpret_cast<sockaddr*>(&to), sizeof to) == 0)
                {
                    connection++;
                    connected = true;
                    Read(s);
                }
            }
            std::unique_lock lock(gate);
            connected = false;
            latest.reset(); // or the old speed would come back on reconnecting
            socket = INVALID_SOCKET;
            if (s != INVALID_SOCKET) closesocket(s);
            if (wake.wait_for(lock, Retry, [this] { return stop; })) return;
        }
    }

    /// Until the connection ends or nothing comes for too long.
    void BridgeClient::Read(std::uintptr_t s)
    {
        std::string unfinished;
        char buffer[4096];
        int count;
        while ((count = recv(s, buffer, sizeof buffer, 0)) > 0)
        {
            unfinished.append(buffer, size_t(count));
            size_t from = 0;
            for (size_t end; (end = unfinished.find('\n', from)) != std::string::npos; from = end + 1)
                Take(std::string_view(unfinished).substr(from, end - from));
            unfinished.erase(0, from);
            if (unfinished.size() > MaxLine) return; // not our bridge
        }
    }

    void BridgeClient::Take(std::string_view line)
    {
        auto data = Telemetry::Parse(line);
        if (!data) return;
        std::lock_guard lock(gate);
        if (!data->notice.empty() && data->notice != lastNotice) notices.push(data->notice);
        lastNotice = data->notice;
        latest = std::move(data);
        age.Restart();
    }
}
