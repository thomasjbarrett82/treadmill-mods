#include "Test.h"

int main()
{
    int skipped = 0;
    for (auto& test : Test::All())
    {
        Test::skipped.clear();
        try { test.run(); }
        catch (const Failed&) { Test::failures++; std::cout << "FAILED  " << test.name << "\n"; continue; }
        catch (const std::exception& e) { Test::failures++; std::cout << "FAILED  " << test.name << ": " << e.what() << "\n"; continue; }
        if (!Test::skipped.empty()) skipped++;
        std::cout << (Test::skipped.empty() ? "passed  " : "skipped ") << test.name << (Test::skipped.empty() ? "" : ": " + Test::skipped) << "\n";
    }
    std::cout << std::format("{} tests, {} failed, {} skipped\n", Test::All().size(), Test::failures, skipped);
    return Test::failures ? 1 : 0;
}
