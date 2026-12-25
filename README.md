# Riftbound: Duel

[![Tests](https://github.com/Momadopo/riftbound-duel-core/actions/workflows/tests.yml/badge.svg)](https://github.com/Momadopo/riftbound-duel-core/actions/workflows/tests.yml)

A 3D elemental fighting game for Windows, made with Unity and C#. Play alone against the computer, or with
2 to 4 PCs on the same local network.

![A fight in the arena](screenshots/combat.png)

![Choosing a fighter](screenshots/selection.png)

## Features

- **Five fighters**, each with an element: earth, electricity, water, fire and air.
- **Combat** with light and heavy attacks, combos, dodges, double jumps, guards and elemental powers.
- **LAN multiplayer** in 1v1 and 2v2, casual or ranked, with an Elo table kept on the host PC.
- **Computer opponent** that finds its way around cover and leaves openings after a hit.
- **Keyboard and gamepad** support.

## How it works

The game is split into several repositories. Git puts each one in its place when you clone this one.

| Repository | Folder here | What it does |
| --- | --- | --- |
| **riftbound-duel** (this one) | `Assets/Game` | Camera, fighters, arena, effects, menus and the Windows build |
| [riftbound-duel-core](https://github.com/Momadopo/riftbound-duel-core) | `Assets/Game/Core` | The game rules and their tests. It does not use Unity |
| [riftbound-duel-multiplayer](https://github.com/Momadopo/riftbound-duel-multiplayer) | `Assets/Game/Net` | LAN play |
| [riftbound-duel-art](https://github.com/Momadopo/riftbound-duel-art) | `Assets/Resources` | Art and sounds |

**Multiplayer:** one PC is the host and decides what really happens, 60 times a second. The other players see
their own movement at once, because their PC predicts it and then corrects itself when the host answers. In a
simulated connection with a 150 ms delay and 3% lost data, 95% of the corrections were about 1 cm or less.

## Run it

1. Install Unity **6000.3.20f1** with Windows Build Support.
2. Clone this repository **with its linked repositories**:

   ```bash
   git clone --recurse-submodules https://github.com/Momadopo/riftbound-duel.git
   ```

3. Add the folder in Unity Hub. In Unity, choose **Riftbound → Open Demo Scene** and press Play.
4. To make a Windows build, choose **Riftbound → Build Windows x64**.

The realistic fighters come from Adobe Mixamo. Their files cannot be shared publicly, so they are not in this
repository. Without them the game uses simpler fighters that are built in code.

Team members can add them by cloning the private repository into the project:

```bash
git clone https://github.com/Momadopo/riftbound-duel-characters.git Assets/Resources/Characters
```

## Controls

| Action | Keyboard and mouse | PlayStation | Xbox |
| --- | --- | --- | --- |
| Move / look | WASD / mouse | Left / right stick | Left / right stick |
| Run | Hold Shift | Hold L1 or L3 | Hold LB or LS |
| Jump, double jump | Space | Cross | A |
| Light / heavy attack | Left / right click | Square / Triangle | X / Y |
| Dodge | Ctrl or E | Circle | B |
| Skill | Q | R1 | RB |
| Pause | Esc | Options | Menu |

## Tests

The 30 checks of the game rules are in [riftbound-duel-core](https://github.com/Momadopo/riftbound-duel-core)
and run on GitHub after every push:

```bash
dotnet run --project Assets/Game/Core/Tests~
```

## Making a change

1. Change the files and commit them in the repository they belong to, for example `Assets/Game/Core`.
2. Then commit in this repository too, so that it points to the new version.

## Credits

- Made by a student team for a university Computer Graphics course.
- Fighters and animations in the screenshots: [Adobe Mixamo](https://www.mixamo.com).
- Announcer voice and impact sounds: [Kenney](https://www.kenney.nl) (CC0).
- Hero pictures, menu background, sky, floor and wall textures were made with an AI image generator.
