# Wall Penetration: Revit add-in

Finds where **ducts and pipes** (design or **MEP Fabrication**) cross **walls** in your model or in **linked** Architecture/Structure models, and places sized **wall sleeves**.
Works in **Revit 2024, 2025, 2026 and 2027**.

> New here? Read **[docs/SETUP.md](docs/SETUP.md)**. It walks you through installing and building in Visual Studio, step by step.

## What you get in Revit

After installing, a **MEP Tools** tab appears with a **Wall Penetration** panel:

| Button | What it does | Changes the model? |
|---|---|---|
| **Find Clashes** | Lists every duct/pipe vs wall crossing in the active view (perpendicular only by default), filtered by wall type: CMU, Concrete, Stud, Shaft, Brick, Other. Double-click a row to zoom to it. Export to Excel. | No |
| **Place Sleeves** | Same detection, then a preview, then places sized sleeves on the wall face. On a rerun it resizes, moves or flags existing sleeves instead of duplicating them. | Yes (one Undo) |

**Sleeve size = MEP outside size + 2 × insulation + clearance**, rounded up.
Example: an 18x14 duct with 1" insulation is 20x16, and with 1" clearance the sleeve is **21x17**.
Clearance depends on the wall type and fire rating, and you edit it in a table in the dialog.

## Repository layout

```
WallPenetration.sln              <- open this in Visual Studio
src/WallPenetration/             the add-in (one project, all Revit versions)
  App.cs                         ribbon tab and buttons
  Commands/                      Find Clashes, Place Sleeves
  Core/                          detection, sizing, placement (no UI)
  Settings/                      JSON rules file
  UI/                            WPF dialog and result grid
  Properties/launchSettings.json F5 starts Revit
tests/WallPenetration.Tests/     sizing tests (run without Revit)
deploy/                          .addin manifest and shared parameter file
docs/                            SETUP guide, sleeve family spec, requirements PDF
build.ps1 / install.ps1          build all versions / install into Revit
```

## Versions

| Revit | .NET | Visual Studio configuration |
|---|---|---|
| 2024 | .NET Framework 4.8 | `Debug R24` / `Release R24` |
| 2025 | .NET 8 | `Debug R25` / `Release R25` |
| 2026 | .NET 8 | `Debug R26` / `Release R26` |
| 2027 | .NET 10 (Visual Studio 2026) | `Debug R27` / `Release R27` |

The Revit API comes from NuGet (`Nice3point.Revit.Api.*`), so you never set Revit DLL paths.
Every push is built on GitHub (Actions tab), and the ready-to-install files can be downloaded as **WallPenetration-addin**.

## Sleeve families

Placement uses two face-based Generic Model families, `WS_Sleeve_Rect` and `WS_Sleeve_Round`. Their names can be changed in the dialog to use your own.
See [docs/FAMILY_SPEC.md](docs/FAMILY_SPEC.md) and [docs/Sleeve_Family_Requirements.pdf](docs/Sleeve_Family_Requirements.pdf).
**Find Clashes does not need any family.**

## Settings

Rules and last-used choices are saved in `%APPDATA%\WallPenetration\settings.json`.
To share one rules file with the team, set the environment variable `WALLPENETRATION_SETTINGS` to a network path.

## Known limits

- Only straight runs are checked (design segments and fabrication straights). Fittings inside a wall are not.
- Vertical risers are ignored, because they run parallel to the wall.
- Voids in a sleeve family cannot cut **linked** walls. That's a Revit limitation.
- Not done yet: fabrication joint-in-wall flag, floor and slab sleeves.
