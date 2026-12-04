# SulfurMP

**SulfurMP is a community multiplayer mod for SULFUR and a continuation of the original multiplayer project, maintained by [Anthony Phan (Phanthony)](https://github.com/Phanthony).**

This repository continues development of the mod with the goal of improving, expanding, and maintaining multiplayer support for SULFUR. It is still an active work in progress: bugs, unfinished systems, and compatibility issues may occur.

<div align="center">
<img width="675" height="520" alt="SulfurMP multiplayer screenshot" src="https://github.com/user-attachments/assets/1d44a974-344f-464c-a0e8-49107a1abf0d" />
<img width="1838" height="778" alt="SulfurMP lobby screenshot" src="https://github.com/user-attachments/assets/cea7a26c-0293-46f4-a761-3e354f2f7dfa" />
</div>

## Features

- Host, join, and browse multiplayer lobbies through the in-game pause menu
- Player movement and state synchronization
- Shared combat and weapon activity
- Enemy, item, level, and world-state synchronization
- Downed-player revival using SULFUR's normal interact control
- ChurchHub return flow when the entire party is down
- Steam networking
- Optional network debug overlay

## Installation

### Requirements

- SULFUR installed through Steam
- BepInEx 5.x for 64-bit games

### Install BepInEx

1. Download **BepInEx 5.x (x64)** from the [official BepInEx releases](https://github.com/BepInEx/BepInEx/releases).
2. Extract it into the SULFUR game directory. This should create `BepInEx/`, `winhttp.dll`, and `doorstop_config.ini`.
3. Start the game once so BepInEx creates its required folders.

The default Steam directory is usually:

```text
Steam\steamapps\common\SULFUR\
```

### Install SulfurMP

1. Download the latest SulfurMP release from [GitHub Releases](https://github.com/Phanthony/Sulfur-Multiplayer/releases/).
2. Extract the downloaded archive.
3. Copy the included `BepInEx` folder into the SULFUR game directory.
4. Launch the game.

Your game directory should look similar to this:

```text
SULFUR/
├── winhttp.dll
├── doorstop_config.ini
├── BepInEx/
│   ├── core/
│   ├── plugins/
│   │   └── SulfurMP/
│   │       └── SulfurMP.dll
│   └── ...
└── Sulfur_Data/
```

## Playing

1. Open the pause menu.
2. Select **MULTIPLAYER**.
3. Host a lobby or join another player's lobby.

Additional controls:

- Press **F9** to open or close the network debug overlay.
- A downed player can be revived by a teammate using SULFUR's normal interact control. The revived player returns with 25% of their maximum health.
- If the whole party is down, the existing death flow sends the party to the ChurchHub.

## Building from Source

### Prerequisites

- A .NET SDK compatible with the project's .NET Standard 2.1 target
- SULFUR installed through Steam
- BepInEx 5 installed in the SULFUR game directory

### Build steps

1. Copy `src/SulfurMP/GamePath.props.example` to `src/SulfurMP/GamePath.props`.
2. Set `<SulfurDir>` in `GamePath.props` to the location of your SULFUR installation.
3. Build the project:

```bash
dotnet build src/SulfurMP/SulfurMP.csproj
```

The build output is automatically copied to:

```text
<SulfurDir>\BepInEx\plugins\SulfurMP\SulfurMP.dll
```

## Development Status

SulfurMP is experimental and under active development. Save files, lobby behavior, and future game updates may introduce compatibility issues. Back up important game data and use the latest release where possible.

## Contributing

Bug reports, compatibility reports, and code contributions are welcome. When reporting an issue, include your SULFUR version, BepInEx version, mod version, relevant log output, and the steps needed to reproduce the problem.

## License

SulfurMP is released under the [MIT License](LICENSE).
