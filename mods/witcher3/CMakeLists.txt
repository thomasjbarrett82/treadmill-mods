cmake_minimum_required(VERSION 3.25)
project(WitcherRun VERSION 1.0.0 LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 23)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

find_package(nlohmann_json CONFIG REQUIRED)
find_package(ZLIB REQUIRED)

# Everything but the way into the game, so that it can be tested without it.
file(GLOB core CONFIGURE_DEPENDS src/WitcherRun/Core/*.cpp src/WitcherRun/Core/*.h src/WitcherRun/*.cpp src/WitcherRun/*.h)
list(FILTER core EXCLUDE REGEX "/Plugin\\.cpp$")
add_library(WitcherRunCore STATIC ${core})
target_include_directories(WitcherRunCore PUBLIC src/WitcherRun)
target_compile_definitions(WitcherRunCore PUBLIC UNICODE _UNICODE NOMINMAX WIN32_LEAN_AND_MEAN)
target_compile_options(WitcherRunCore PUBLIC /utf-8 /W4 /permissive-)
target_link_libraries(WitcherRunCore PUBLIC nlohmann_json::nlohmann_json PRIVATE ZLIB::ZLIB ws2_32 shell32 user32 ole32)

# The course builder: a program of its own, which needs neither the game running nor TW3SE.
include(../shared/course-builder/CourseBuilder.cmake)
add_course_builder(WitcherRunCore)

# The tests run the mod's Lua in the same version of Lua as TW3SE.
find_package(Lua 5.4 REQUIRED)
file(GLOB tests CONFIGURE_DEPENDS tests/*.cpp tests/*.h ../shared/course-builder/tests/*.cpp)
add_executable(WitcherRunTests ${tests})
target_link_libraries(WitcherRunTests PRIVATE CourseBuilderLib WitcherRunCore ${LUA_LIBRARIES} ws2_32)
target_include_directories(WitcherRunTests PRIVATE tests ../shared/course-builder/tests ${LUA_INCLUDE_DIR})
target_compile_definitions(WitcherRunTests PRIVATE LUA_SCRIPTS="${CMAKE_CURRENT_SOURCE_DIR}/src/WitcherRun/lua" TESTS="${CMAKE_CURRENT_SOURCE_DIR}/tests" SAMPLES="${CMAKE_CURRENT_SOURCE_DIR}/../../protocol/samples")

option(WITCHERRUN_PLUGIN "Build the plugin, not only the tests" ON)
if(WITCHERRUN_PLUGIN)
    include(FetchContent)
    # Only the headers are used. TW3SE 1.4.5; the mod works with 1.4.3 and later. Its licence does not allow commercial use.
    FetchContent_Declare(TW3SE GIT_REPOSITORY https://github.com/MaximdeWinter/TW3SE.git GIT_TAG a1776d842058f84b7a76d4f802a0af2a0ebf1910 SOURCE_SUBDIR none)
    FetchContent_MakeAvailable(TW3SE)
    add_library(WitcherRun SHARED src/WitcherRun/Plugin.cpp)
    target_include_directories(WitcherRun SYSTEM PRIVATE ${tw3se_SOURCE_DIR}/include)
    target_link_libraries(WitcherRun PRIVATE WitcherRunCore)
endif()
