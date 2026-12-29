#pragma once

#include <functional>
#include <thread>

#include <WinSock2.h>

#include "Core/Basics.h"
#include "Test.h"

using namespace WitcherRun;

inline bool Eventually(const std::function<bool()>& condition, double seconds = 15)
{
    Stopwatch clock;
    while (clock.Seconds() < seconds)
    {
        if (condition()) return true;
        std::this_thread::sleep_for(std::chrono::milliseconds(20));
    }
    return condition();
}
inline void Pause(double seconds) { std::this_thread::sleep_for(std::chrono::duration<double>(seconds)); }

/// Stands in for the bridge.
struct Server
{
    SOCKET listener = socket(AF_INET, SOCK_STREAM, 0), client = INVALID_SOCKET;
    int port = 0;
    Server()
    {
        sockaddr_in at{};
        at.sin_family = AF_INET;
        at.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
        int size = sizeof at;
        bind(listener, reinterpret_cast<sockaddr*>(&at), size);
        listen(listener, 5);
        getsockname(listener, reinterpret_cast<sockaddr*>(&at), &size);
        port = ntohs(at.sin_port);
    }
    ~Server() { Drop(); closesocket(listener); }
    void Accept() { client = accept(listener, nullptr, nullptr); }
    void Drop() { if (client != INVALID_SOCKET) closesocket(client); client = INVALID_SOCKET; }
    void Say(const std::string& text) { send(client, text.data(), int(text.size()), 0); }
};
struct Winsock { Winsock() { WSADATA data; WSAStartup(MAKEWORD(2, 2), &data); } ~Winsock() { WSACleanup(); } };
