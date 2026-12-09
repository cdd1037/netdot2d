function(netdot2d_add_embedded_sdl)
  file(REAL_PATH "${NETDOT2D_SDL_SRC}" source)
  set(staged "${CMAKE_CURRENT_BINARY_DIR}/sdl-source")
  cmake_path(IS_PREFIX source "${staged}" NORMALIZE inside_source)
  if(inside_source)
    message(FATAL_ERROR "The embedded SDL build directory must be outside NETDOT2D_SDL_SRC.")
  endif()

  # SDL does not expose a CMake switch for DynAPI. Patch just the staged copy,
  # and reject a changed upstream header instead of silently leaving it enabled.
  set(header "${source}/src/dynapi/SDL_dynapi.h")
  set_property(DIRECTORY APPEND PROPERTY CMAKE_CONFIGURE_DEPENDS "${header}" "${source}/CMakeLists.txt")
  file(READ "${header}" dynapi)
  set(enabled "#ifndef SDL_DYNAMIC_API\n#define SDL_DYNAMIC_API 1\n#endif")
  string(FIND "${dynapi}" "${enabled}" match)
  if(match EQUAL -1)
    message(FATAL_ERROR "Unrecognized SDL DynAPI header in ${source}; review the embedded SDL configuration.")
  endif()
  string(REPLACE "${enabled}"
    "/* NetDot2D: the embedded build uses direct SDL calls. */\n#define SDL_DYNAMIC_API 0"
    dynapi "${dynapi}")
  file(COPY "${source}/" DESTINATION "${staged}"
    PATTERN ".git" EXCLUDE PATTERN "build" EXCLUDE PATTERN "cmake-build-*" EXCLUDE
    PATTERN "SDL_dynapi.h" EXCLUDE)
  file(CONFIGURE OUTPUT "${staged}/src/dynapi/SDL_dynapi.h" CONTENT "@dynapi@" @ONLY)

  # Keep the same subsystem choices as the separate Linux SDL build.
  foreach(option STATIC VIDEO GPU VULKAN X11 DIALOG)
    set(SDL_${option} ON)
  endforeach()
  foreach(option SHARED TEST_LIBRARY TESTS EXAMPLES INSTALL CAMERA JOYSTICK HAPTIC SENSOR
                 RENDER POWER WAYLAND X11_XTEST OPENGL OPENGLES)
    set(SDL_${option} OFF)
  endforeach()
  set(SDL_AUDIO "${NETDOT2D_AUDIO}")
  set(SDL_ALSA "${NETDOT2D_AUDIO}")
  set(CMAKE_POSITION_INDEPENDENT_CODE TRUE)
  set(CMAKE_INTERPROCEDURAL_OPTIMIZATION_RELEASE TRUE)
  add_subdirectory("${staged}" "${CMAKE_CURRENT_BINARY_DIR}/sdl-build" EXCLUDE_FROM_ALL)
endfunction()
