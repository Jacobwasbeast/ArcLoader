cmake_minimum_required(VERSION 3.20)
project(ArcC1Host LANGUAGES C CXX)
if(ARC_ZLIB_DIR)
    add_subdirectory("${ARC_ZLIB_DIR}" zlib)
    add_library(ZLIB::ZLIB ALIAS lce_zlib)
else()
    find_package(ZLIB REQUIRED)
endif()
add_executable(c1host
    c1host.cpp
    ../c1/c1a64.cpp
    ../c1/c1base.cpp
    ../c1/c1call.cpp
    ../c1/c1driver.cpp
    ../c1/c1gen.cpp
    ../c1/c1image.cpp
    ../c1/c1map.cpp
    ../c1/c1meta.cpp
    ../c1/c1nro.cpp
    ../c1/c1ppc.cpp
    ../c1/c1rpl.cpp
    ../c1/c1world.cpp
)
set_target_properties(c1host PROPERTIES CXX_STANDARD 17 CXX_STANDARD_REQUIRED YES)
if(MSVC)
    target_compile_definitions(c1host PRIVATE _CRT_SECURE_NO_WARNINGS)
else()
    target_compile_options(c1host PRIVATE -fno-exceptions -fno-rtti -fno-strict-aliasing)
endif()
if(MINGW)
    target_link_options(c1host PRIVATE -static -s)
endif()
target_link_libraries(c1host PRIVATE ZLIB::ZLIB)
install(TARGETS c1host RUNTIME DESTINATION .)
