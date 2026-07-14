cmake_minimum_required(VERSION 3.20)
project(GameMemEngine VERSION 1.0.0 LANGUAGES C CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

option(GME_USE_ZYDIS "Enable Zydis disassembler" ON)

set(GME_SOURCES
    src/process_manager.cpp
    src/scan_helper.cpp
    src/memory_scanner.cpp
    src/disasm_helper.cpp
    src/breakpoint_manager.cpp
    src/gme_exports.cpp
)

add_library(GameMemEngine SHARED ${GME_SOURCES})
target_include_directories(GameMemEngine PUBLIC include PRIVATE src)
target_compile_definitions(GameMemEngine PRIVATE GME_EXPORTS)
target_link_libraries(GameMemEngine PRIVATE psapi dbghelp)

if(GME_USE_ZYDIS)
    include(FetchContent)
    FetchContent_Declare(
        zydis
        GIT_REPOSITORY https://github.com/zyantific/zydis.git
        GIT_TAG        v4.1.0
    )
    set(ZYDIS_BUILD_TOOLS OFF CACHE BOOL "" FORCE)
    set(ZYDIS_BUILD_EXAMPLES OFF CACHE BOOL "" FORCE)
    FetchContent_MakeAvailable(zydis)
    target_link_libraries(GameMemEngine PRIVATE Zydis)
    target_compile_definitions(GameMemEngine PRIVATE GME_HAS_ZYDIS)
    target_include_directories(GameMemEngine PRIVATE ${zydis_SOURCE_DIR}/include)
endif()

set_target_properties(GameMemEngine PROPERTIES
    OUTPUT_NAME "GameMemEngine"
    RUNTIME_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/bin"
    LIBRARY_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/bin"
    ARCHIVE_OUTPUT_DIRECTORY "${CMAKE_BINARY_DIR}/lib"
)

install(TARGETS GameMemEngine RUNTIME DESTINATION bin)
