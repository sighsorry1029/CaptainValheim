# Original Mono key-hint patch regression

This runner loads the unmodified game assemblies and final merged CaptainValheim
and SecondaryAttacks DLLs in the installed game's Mono runtime. It never starts
Unity, opens a save, or executes the key-hint UI method.

```powershell
dotnet build CaptainValheim.csproj -c Debug -p:DeployToGame=true
dotnet build tools/KeyHintsMono/KeyHintsMono.csproj -c Debug
& 'C:/Users/blizz/.codex/references/valheim/tools/unitypy-resource-review-r1/Scripts/python.exe' `
  tools/KeyHintsMono/run_mono.py `
  'C:/Program Files (x86)/Steam/steamapps/common/Valheim' `
  bin/Debug/CaptainValheim.dll `
  'C:/Users/blizz/RiderProjects/SecondaryAttacks/bin/Debug/SecondaryAttacks.dll' `
  tools/KeyHintsMono/bin/Debug/net48/KeyHintsMono.exe
```

2026-11-26: **14 checks passed** on original Windows client Valheim 1.0.30.
The checks identify why the old expected-nine parent-write matcher fails, install
the real CaptainValheim patch and SecondaryAttacks postfix in both orders, inspect
all eight filtered selection sites, the native hide gate and six child filters,
and remove/reinstall SecondaryAttacks to force Harmony recompilation.

Player static initialization requires `Animator.StringToHash`. This runner alone
substitutes its unused animation IDs at the native boundary with a Harmony prefix.
No game assembly is publicized, rewritten or saved. The host can print an unresolved
`StringToHash_Injected` internal-call notice while Harmony compiles that boundary;
this is a limitation of hosting Mono without Unity, not a game-install diagnosis.

This verifies real Harmony/Mono compilation and patch registration, not rendered
HUD behavior, game input, multiplayer, saving or network ownership. Broader static
and managed policy checks are in `../CompatibilityChecks`.
