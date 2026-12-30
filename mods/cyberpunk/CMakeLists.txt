cmake_minimum_required(VERSION 3.25)
project(CyberRun VERSION 1.0.0 LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 23)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

find_package(nlohmann_json CONFIG REQUIRED)

# Everything but the way into the game, so that it can be tested without it.
file(GLOB core CONFIGURE_DEPENDS src/CyberRun/Core/*.cpp src/CyberRun/Core/*.h src/CyberRun/*.cpp src/CyberRun/*.h)
list(FILTER core EXCLUDE REGEX "/Plugin\\.cpp$")
add_library(CyberRunCore STATIC ${core})
target_include_directories(CyberRunCore PUBLIC src/CyberRun)
target_compile_definitions(CyberRunCore PUBLIC UNICODE _UNICODE NOMINMAX WIN32_LEAN_AND_MEAN)
target_compile_options(CyberRunCore PUBLIC /utf-8 /W4 /permissive-)
target_link_libraries(CyberRunCore PUBLIC nlohmann_json::nlohmann_json PRIVATE ws2_32 shell32 user32 ole32)

include(../shared/course-builder/CourseBuilder.cmake)
add_course_builder(CyberRunCore)

# The tests run the mod's Lua in the same kind of Lua as Cyber Engine Tweaks.
find_path(LUAJIT_INCLUDE lua.hpp PATH_SUFFIXES luajit REQUIRED)
find_library(LUAJIT_LIBRARY NAMES lua51 luajit REQUIRED)
file(GLOB tests CONFIGURE_DEPENDS tests/*.cpp tests/*.h ../shared/course-builder/tests/*.cpp)
add_executable(CyberRunTests ${tests})
target_link_libraries(CyberRunTests PRIVATE CourseBuilderLib CyberRunCore ${LUAJIT_LIBRARY} ws2_32)
target_include_directories(CyberRunTests PRIVATE tests ../shared/course-builder/tests ${LUAJIT_INCLUDE})
target_compile_definitions(CyberRunTests PRIVATE LUA_SCRIPTS="${CMAKE_CURRENT_SOURCE_DIR}/src/CyberRun/lua"
    COURSES="${CMAKE_CURRENT_SOURCE_DIR}/courses" TESTS="${CMAKE_CURRENT_SOURCE_DIR}/tests" SAMPLES="${CMAKE_CURRENT_SOURCE_DIR}/../../protocol/samples")

option(CYBERRUN_PLUGIN "Build the plugin, not only the tests" ON)
if(CYBERRUN_PLUGIN)
    include(FetchContent)
    # Matches RED4ext 1.32. The branch moves with the game, so it is held at one commit.
    FetchContent_Declare(RED4extSDK GIT_REPOSITORY https://github.com/WopsS/RED4ext.SDK.git GIT_TAG f9b8e14)
    FetchContent_MakeAvailable(RED4extSDK)
    add_library(CyberRun SHARED src/CyberRun/Plugin.cpp)
    target_link_libraries(CyberRun PRIVATE CyberRunCore RED4ext::RED4ext.SDK)
endif()
