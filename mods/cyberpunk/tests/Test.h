#pragma once

#include <format>
#include <functional>
#include <iostream>
#include <string>
#include <vector>

/// As much of a test framework as this needs.
struct Test
{
    static std::vector<Test>& All() { static std::vector<Test> all; return all; }
    static inline int failures = 0;
    static inline std::string skipped;
    Test(const char* name, std::function<void()> run) : name(name), run(std::move(run)) { All().push_back(*this); }
    const char* name;
    std::function<void()> run;
};

struct Failed {};

template <class T>
std::string Print(const T& value)
{
    if constexpr (requires { std::format("{}", value); }) return std::format("{}", value);
    else return "?";
}

#define JOIN2(a, b) a##b
#define JOIN(a, b) JOIN2(a, b)
#define TEST(name) static void JOIN(Run, __LINE__)(); static Test JOIN(test, __LINE__)(name, JOIN(Run, __LINE__)); static void JOIN(Run, __LINE__)()
#define FAIL(text) do { std::cout << "    " << __FILE__ << ":" << __LINE__ << ": " << (text) << "\n"; throw Failed(); } while (false)
#define CHECK(condition) do { if (!(condition)) FAIL("false: " #condition); } while (false)
#define EQUAL(expected, actual) do { auto want = (expected); auto got = (actual); if (!(want == got)) FAIL("expected " + Print(want) + ", got " + Print(got) + ": " #actual); } while (false)
#define BETWEEN(value, low, high) do { double is = (value); if (!(is >= (low) && is <= (high))) FAIL(std::format("{} is not between {} and {}: ", is, double(low), double(high)) + #value); } while (false)
#define SKIP(why) do { Test::skipped = why; return; } while (false)
