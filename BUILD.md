# Building HomesteadGlow

## Requirements

- .NET SDK 10
- A local Vintage Story 1.22.7 installation or a 1.23.0-rc.1 installation.
- Python 3.9 or newer for packaging and the optional static checks.
- Pillow and DejaVu Sans for the optional text layout checks.

Use the installation directory, not the user data directory. It must contain VintagestoryAPI.dll, VintagestoryLib.dll, Lib/protobuf-net.dll and Lib/Newtonsoft.Json.dll. Game assemblies are referenced from that directory and not copied into the production package.

## Windows (PowerShell)

From the repository root:

```powershell
$env:VINTAGE_STORY_PATH = "C:\Games\Vintagestory"
dotnet build HomesteadGlow.csproj -c Release
python scripts/package.py
```

## Linux / macOS shell

```sh
export VINTAGE_STORY_PATH="/path/to/Vintagestory"
dotnet build HomesteadGlow.csproj -c Release
python3 scripts/package.py
```

Adjust the directory to your installation. You can also pass `-p:VintageStoryPath="..."` to dotnet or `--game-path "..." ` to the packaging script. The script accepts `--dotnet` to select an alternative SDK executable.

## Output

The production DLL is in `bin/Release/net10.0/HomesteadGlow.dll`. The packaging script builds the production project and writes `dist/HomesteadGlow_0.4.2.zip` with modinfo.json, assets, DLL, the license and accompanying documentation at the ZIP root. It does not include game libraries or test mods. Publish the contents of this source repository alongside a corresponding binary release.

## Verification

First build the production DLL in **Release**, as the core test and server probe projects reference that build. With VINTAGE_STORY_PATH set as above:

```sh
dotnet run --project verification/core/CoreTests.csproj -c Release
dotnet run --project verification/handbook/HandbookTests.csproj -c Release -- .
python -m pip install Pillow
python verification/check_editor.py
python verification/check_text_layout.py
python verification/check_client_controls.py
python verification/check_technical.py
```

The handbook test also requires Mods/VSSurvivalMod.dll in your game installation. Layout scripts default to the standard Linux DejaVu Sans path; set the environment variable HG_TEST_FONT to an absolute path to DejaVuSans.ttf on other systems. On Ubuntu install `fonts-dejavu-core` if needed.

The optional shader check uses Mesa/OpenGL on Linux and the game shader sources:

```sh
python verification/check_shader.py assets/homesteadglow/shaders "$VINTAGE_STORY_PATH/assets/game/shaders"
```

The GitHub static-check workflow runs tests that do not require a game installation. Game API tests and runtime playtests are run locally.

## Dedicated server probes (advanced)

The source under verification/server and verification/rc1-server contains development probes for a disposable migration fixture world (ten decorations plus the bg037-expected fixture). That private world is deliberately not included. These probes are not standalone integration tests for an arbitrary world. They exercise migration, saved geometry, server placement/collision/claims, routing and packet handling against the actual game runtime. The RC1 probe also verifies crafting outputs.

Never install either probe into a production world. Keep fixture worlds and server logs outside the repository. See [TEST-RESULTS.md](TEST-RESULTS.md) for the recorded release checks and limitations.
