cmake_minimum_required(VERSION 3.24)
project(NetDot2DToolchainCheck LANGUAGES C CXX)

set(CMAKE_INTERPROCEDURAL_OPTIMIZATION TRUE)
add_library(netdot2d_ipo_c STATIC probe.c)
add_executable(netdot2d_ipo_check main.cpp)
target_link_libraries(netdot2d_ipo_check PRIVATE netdot2d_ipo_c)
