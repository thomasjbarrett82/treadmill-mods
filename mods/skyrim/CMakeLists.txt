cmake_minimum_required(VERSION 3.25)
project(SkyRun VERSION 1.0.0 LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 23)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

find_package(nlohmann_json CONFIG REQUIRED)
find_package(ZLIB REQUIRED)

# Everything that does not need the game, so that it can be tested without it.
file(GLOB core CONFIGURE_DEPENDS src/SkyRun/Core/*.cpp src/SkyRun/Core/*.h)
add_library(SkyRunCore STATIC ${core})
target_include_directories(SkyRunCore PUBLIC src/SkyRun)
target_compile_definitions(SkyRunCore PUBLIC UNICODE _UNICODE NOMINMAX WIN32_LEAN_AND_MEAN)
target_compile_options(SkyRunCore PUBLIC /utf-8 /W4 /permissive-)
target_link_libraries(SkyRunCore PUBLIC nlohmann_json::nlohmann_json PRIVATE ZLIB::ZLIB ws2_32 shell32)

include(../shared/course-builder/CourseBuilder.cmake)
add_course_builder(SkyRunCore)
# These two do not need the game either.
target_sources(CourseBuilderLib PRIVATE src/SkyRun/Settings.cpp src/SkyRun/Keys.cpp)
target_link_libraries(CourseBuilderLib PRIVATE user32 ole32)

file(GLOB tests CONFIGURE_DEPENDS tests/*.cpp tests/*.h ../shared/course-builder/tests/*.cpp)
add_executable(SkyRunTests ${tests})
target_link_libraries(SkyRunTests PRIVATE CourseBuilderLib SkyRunCore ZLIB::ZLIB ws2_32)
target_include_directories(SkyRunTests PRIVATE tests ../shared/course-builder/tests)
target_compile_definitions(SkyRunTests PRIVATE
    COURSES="${CMAKE_CURRENT_SOURCE_DIR}/courses" SAMPLES="${CMAKE_CURRENT_SOURCE_DIR}/../../protocol/samples")

option(SKYRUN_PLUGIN "Build the plugin, not only the tests" ON)
if(SKYRUN_PLUGIN)
    include(FetchContent)
    set(BUILD_TESTS OFF CACHE BOOL "" FORCE)
    set(COMMONLIB_PREBUILT ON CACHE BOOL "Download the library instead of compiling it for a quarter of an hour")
    FetchContent_Declare(CommonLibSSE GIT_REPOSITORY https://github.com/alandtse/CommonLibSSE-NG.git GIT_TAG v22.6.0)
    FetchContent_MakeAvailable(CommonLibSSE)
    find_package(imgui CONFIG REQUIRED)

    file(GLOB plugin CONFIGURE_DEPENDS src/SkyRun/*.cpp src/SkyRun/*.h)
    add_commonlibsse_plugin(SkyRun SOURCES ${plugin})
    target_precompile_headers(SkyRun PRIVATE src/SkyRun/PCH.h)
    target_link_libraries(SkyRun PRIVATE SkyRunCore imgui::imgui d3d11 dxgi)
endif()
