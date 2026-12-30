<p align="center">
  <img src="docs/images/logo.png" width="300" alt="Link to the First logo: a golden game cartridge with the Roman numeral I on its label">
</p>

<h1 align="center">Link to the First</h1>

<p align="center">
  <b>The original NES Zelda, both quests, played inside the <a href="https://github.com/Lejiww/Triforge">Triforge</a> engine from your own ROM.</b><br>
  Early test 0.24.0
</p>

<p align="center">
  <a href="https://github.com/cloudhaacker/Link-to-the-First/releases"><b>Download</b></a> &nbsp;·&nbsp;
  <a href="docs/OPTIONS.md"><b>All the options explained</b></a> &nbsp;·&nbsp;
  <a href="https://github.com/cloudhaacker/Link-to-the-First/issues"><b>Report a problem</b></a>
</p>

<p align="center">
  <img src="docs/images/overworld.jpg" width="800" alt="Link on the first screen of the quest, in the Zelda 3 look, with cloud shadows passing over">
</p>

The mod reads your NES Zelda ROM on your computer and builds the game from it: the same land, caves, dungeons and secrets, with Zelda 3's graphics and some comforts the original never had. If you would rather have it as it was, switch to the NES look and screen-by-screen scrolling.

> **This is an early test.** Both quests are in, from the first sword to the ending, but nobody has reported playing either from start to finish yet. Expect rough edges, and please tell us about them.

## What you need

- **Triforge**, set up and running
- **Your own NES Zelda ROM**, as an unzipped `.nes` file

**No ROM is included. Please don't ask for one or post links to one.** The mod holds no Nintendo data: no graphics, music, text or maps. Everything comes from your own files, on your own computer.

## Install

1. Download the `.tfmod` file from the [Releases page](https://github.com/cloudhaacker/Link-to-the-First/releases).
2. Drop it on the Triforge launcher's window, or add it under **My mods**, and install it into a profile. The launcher says the mod is not from its catalogue and asks you to confirm.
3. Start the game and choose your `.nes` file when the mod asks.
4. Start a **new** game file.

Give the mod a profile of its own if you also play Zelda 3 in Triforge.

## What is in it

**The quest**
- All 128 screens of the overworld, with their caves, shops and hidden ways
- All nine dungeons with their bosses, up to Ganon
- The second quest, with its own nine dungeons, secrets and rules. It is offered after the ending, or name a new game file ZELDA
- Zelda, and the original ending and credits run from your ROM
- The original title, story and treasure list

**Two looks**
- Zelda 3's graphics for the land, the dungeons, the enemies and the opening. What Zelda 3 has no match for is repainted to fit in.
- The NES look, with your ROM's own graphics for everything, Link included
- Switch between them at any time while playing

**Comforts**
- A saved game goes on where you saved it, or at the first screen as in the original
- Smooth scrolling, or screen by screen as in 1986
- Live maps of the land and the dungeons that fill in as you explore, with a closer view of both
- Hints for hidden walls, bushes and rocks, if you want them: a chime when one is near, signs on the map, or only what you can open now
- Lamp light in caves and dungeons, and dark rooms that need your candle
- Zelda 1 or Zelda 3 rules for the sword beam

**Music**
- Zelda 1's songs from your ROM, Zelda 3's songs, or your own files
- One choice for everything, or a different song for each place and dungeon

**Sound effects**
- Zelda 1's own from your ROM, or Zelda 3's: with the look, always the same, or a kind at a time
- With Zelda 1's, the sea is heard along the coast and a boss roars from rooms away

**Achievements**
- Dozens of the quest's own, shown on Triforge's achievements page

<p align="center">
  <img src="docs/images/title.jpg" width="800" alt="The original title screen, repainted in the Zelda 3 look">
</p>

| The land, filling in as you explore | Up close |
|---|---|
| ![The whole map with the explored screens shown](docs/images/map-whole-land.jpg) | ![The map up close, with Link's place marked](docs/images/map-close.jpg) |

| A dungeon with its map and compass | The options |
|---|---|
| ![Every room of Level 1 on the map](docs/images/dungeon-map.jpg) | ![The mod's options menu](docs/images/options.jpg) |

## Controls

| Press | What it does |
|---|---|
| L + R together | Smooth scrolling or screen by screen |
| L + R held for a second | Zelda 3 look or NES look |
| X | The map of the land, or of the dungeon you are in |

Everything else is Triforge's own controls. [Every option is explained here](docs/OPTIONS.md).

## Your own music

You don't need any other mod for this.

1. In the mod's options, open **Music** and press **Open the music folder**.
2. Make a folder there for your set, and put your songs in it (`.mp3`, `.ogg`, `.wav` or `.pcm`).
3. Open **Music** again and choose **Use a whole set**, or pick songs one place at a time.

If you use the Music packs mod, its packs show up in the list by themselves. [More about music](docs/OPTIONS.md#music).

## What is planned

- A choose-your-file screen in Zelda 1's look
- Falling rocks and Zoras
- Bait that draws enemies
- More of the NES look: the status bar, bombs and explosions
- New art for the bosses in the Zelda 3 look
- Square-cornered cliffs, closer to the original map
- A place on the launcher's own Browse page

Plans can change, and nothing here has a date.

## Found a problem?

[Open an issue](https://github.com/cloudhaacker/Link-to-the-First/issues) and say:

- where you were (the dungeon's number, or a screenshot of the map)
- what happened, and what you expected
- which look and which scrolling you were using

Attach `mods.log` from the `Mods` folder of your Triforge profile if you can. **Never attach your ROM.**

## Who made it

- **cloudhaacker**: the ideas, the design and the testing
- **Claude, Anthropic's AI**: all of the code
- **[@EliParker28](https://www.youtube.com/@EliParker28)** on YouTube: the idea for the hints
- **[Lejiww](https://github.com/Lejiww)**: Triforge, the engine it runs on

This is a fan project. It is not connected with Nintendo or endorsed by it. The Legend of Zelda and everything in it belong to Nintendo.

## License

The mod's code is under the [MIT license](LICENSE): use it as you like, and keep the credit. That covers this mod only, not Zelda, whose names, art and music in the screenshots are Nintendo's.

## Building it yourself

The code is in the `src` folder. With the .NET 9 SDK and a built copy of Triforge:

    dotnet build src -c Release -p:TriforgeDir=<the folder that holds Triforge.Api.dll>
