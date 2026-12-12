// In a game project the pack is adjacent to the executable and normal arguments belong to the game.
return NetDot2D.Runtime.Bindings.Run(args is [] or ["capture", ..] or ["-h" or "--help"] ? args : ["--", .. args]);
