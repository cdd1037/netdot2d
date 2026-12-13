# Native per-pixel alpha acceptance

Run in a desktop session with a rebuilt bridge from the current checkout
(and the normal publish tools for the selected backend). This is opt-in.

```sh
NETDOT2D_TEST_BRIDGE_DIR=/absolute/path/to/native tests/platform/NativeWindowAlpha/check.sh metal
NETDOT2D_TEST_BRIDGE_DIR=C:/path/to/native tests/platform/NativeWindowAlpha/check.sh d3d12
NETDOT2D_TEST_BRIDGE_DIR=/absolute/path/to/native tests/platform/NativeWindowAlpha/check.sh vulkan
```

Use Git Bash for the Windows command. The Vulkan option uses Linux/X11, and
requires a compositing window manager to verify visual transparency.

1. Check the startup log reports the intended GPU backend (`metal`,
   `direct3d12`, or `vulkan`) without an opaque-fallback warning for the
   **Transparent** child. The **Opaque control** child must remain opaque.
2. The empty client area of the Transparent child must reveal the blue/green
   checker underneath; the red area must tint both colors, and the white
   block must stay opaque. The fixture uses borderless children. Old X11
   window managers can still wrap them in opaque frames; in an isolated Xvfb
   pixel test, use a compositor and set `SDL_X11_FORCE_OVERRIDE_REDIRECT=1`
   to bypass these frames. Do not set it for normal desktop use.
3. Resize several times, hide/show, then close/reopen using the root buttons.
   Move the app to another DPI/display if available. Verify the transparent child still composites and the root heartbeat
   at the bottom keeps updating. Click **Click once** on an opaque part of
   each child and check the counter immediately increments once. Transparent
   visuals are not inherently a request for mouse passthrough.
4. Add `NETDOT2D_ALPHA_EXERCISE=1` for an automated short lifecycle run.
   It opens both native children, resizes, hides/shows, destroys/recreates,
   and exits with a marker. Use a process timeout in an automated runner
   so that a stalled GPU is reported rather than waiting forever. This
   checks liveness, **not** what the desktop compositor displays: visually
   inspect the overlapping windows in a normal run as well.
