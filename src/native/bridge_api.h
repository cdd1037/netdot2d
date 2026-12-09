#ifndef NETDOT2D_BRIDGE_API_H
#define NETDOT2D_BRIDGE_API_H

// Linux already supplies the ABI allowlist through bridge.exports.
#if defined(_WIN32)
#define NETDOT2D_API __declspec(dllexport)
#elif defined(__APPLE__)
#define NETDOT2D_API __attribute__((visibility("default")))
#else
#define NETDOT2D_API
#endif

#endif
