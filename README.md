# Wall Sleeves for Revit

A Revit add-in for **Revit 2024, 2025, 2026 and 2027** that finds where ducts, pipes, cable trays and conduits cross walls, in the host model or in linked models, and places correctly sized wall sleeves.

**Sleeve size = MEP size + 2 × insulation + clearance, rounded up.**
For example, an 18x14 duct with 1" insulation is 20x16, and with 1" clearance the sleeve is **21x17**.
Clearance depends on the wall type (CMU, Concrete, Stud, Shaft...) and the wall's fire rating.

## Find Clashes (report only)

**MEP Tools > Sleeves > Find Clashes** runs the same detection but **places nothing** (read-only command).
It defaults to the **active view** (for example a floor plan like THIRD FLOOR WIP) and to **perpendicular crossings only** (within 5° of square, editable).
Ducts and pipes can be design elements or **MEP Fabrication** parts. Walls come from the host and/or linked models, filtered by the wall-type checkboxes (CMU, Concrete, Stud, Shaft, Brick, and **Other** for walls no keyword matches).
The result grid lists each crossing with MEP size, insulation, wall type, wall ID, fire rating, angle, level and the sleeve size that would be needed. Double-click a row to zoom, or export to Excel.

## How it works for the user

1. **MEP Tools > Sleeves > Wall Sleeves** on the ribbon opens the dialog.
2. **Sources.** Tick which models give walls (host, Architecture link, Structure link) and which give MEP (host, Mechanical link, Plumbing link). Links are pre-ticked by name (ARCH/STR for walls, MECH/PLMB/MEP for MEP). Unloaded links are greyed out.
3. **Elements.** Ducts and Pipes (design and MEP Fabrication straights), Cable trays, Conduits, a perpendicular-only filter, and a minimum size to skip small pipes.
4. **Scope.** Whole model, active view (including linked elements visible in the view), or one level.
5. **Wall types.** Checkboxes for CMU, Concrete, Shaft, Stud, Brick. Each one matches wall type names and layer materials by keyword, and you can edit or add rows.
6. **Sizing rules.** A clearance table by wall category and fire rating (see below).
7. **Detect penetrations** shows a **preview grid**: status, MEP, system, size, insulation, wall type, rating, sleeve size, clearance, depth, level and source link. Double-click a row to zoom to it. Untick rows to skip them. **Export to Excel (CSV)** saves the grid.
8. **Place / update ticked sleeves** runs as one transaction, so one Undo reverts the whole run. A summary shows the counts placed, resized, replaced, orphaned and errors, and the changed sleeves are selected.

### Statuses in the preview

| Status | Meaning | Ticked by default |
|---|---|---|
| New | No sleeve here yet | Yes |
| Existing | A sleeve with this Sleeve ID already matches | No |
| Resize | Sleeve exists, but the duct, insulation or rule changed its size | Yes |
| Move | The penetration moved or changed shape, so the sleeve is replaced | Yes |
| Manual | An untracked sleeve already sits within 2" | No |
| Skewed | Crosses more than 60° from square, or no wall face was found | No |
| Orphan | A tracked sleeve whose duct, pipe or wall is gone. Ticking it sets `WS_Status = Orphan` and never deletes it | No |

Orphans are only reported for **Whole model** runs, and only for sleeves whose source models were part of the run.

## Sizing rules

Rules live in `%APPDATA%\WallSleeve\settings.json`, and you edit them in the dialog. To share one rules file with the team, set the environment variable `WALLSLEEVE_SETTINGS` to a network path.

| Wall category | Fire rating | Rect clearance | Round clearance | Round up to |
|---|---|---|---|---|
| * | * | 1" | 1" | 1" |
| Stud | 0 (unrated) | 1" | 1" | 1" |
| CMU | * | 1" | 1" | 1" |
| Concrete | * | 2" | 2" | 1" |
| * | 1 hr | 2" | 2" | 1" |
| * | 2 hr | 2" | 2" | 1" |

- `*` means any. The most specific rule wins, and a fire-rating match beats a category match, so a 2 hr stud wall uses the 2 hr rule.
- The fire rating is read from the wall type's **Fire Rating** parameter (or the instance's). It understands "1 HR", "2-Hour", "60 min" and plain numbers.
- Clearance is the **total** added to each dimension (1" = ½" each side).
- Round pipes and round ducts get round sleeves, picked from a standard size list (1½", 2", 2½", 3", 4", 5", 6", 8", 10", 12", and so on). You can switch this off to get square sleeves.
- Skewed crossings are enlarged by 1/cos(angle) so the pipe still fits. You can switch this off too.
- Sleeve depth = wall thickness + optional extra depth.

## Data written to each sleeve

Shared parameters with fixed GUIDs ([deploy/WallSleeve_SharedParameters.txt](deploy/WallSleeve_SharedParameters.txt)), bound automatically to Generic Models:
`WS_SleeveId`, `WS_System`, `WS_MepSize`, `WS_Insulation`, `WS_WallCategory`, `WS_WallType`, `WS_FireRating`, `WS_Clearance`, `WS_SourceLink`, `WS_Status`.

`WS_SleeveId` ties the sleeve to its duct or pipe and its wall (by UniqueId and link instance). That's how a rerun finds, resizes, moves and flags existing sleeves without duplicating them.

## Families

You need two face-based Generic Model families, `WS_Sleeve_Rect` and `WS_Sleeve_Round`. Follow **[docs/FAMILY_SPEC.md](docs/FAMILY_SPEC.md)** to build them in Revit 2024 (about 15 minutes each), then put them in `families\` before installing, or load them into your template.

## Build and install

Requirements: Windows, and the [.NET 10 SDK](https://dotnet.microsoft.com/download), which also builds the .NET 4.8 and .NET 8 targets.

```powershell
.\build.ps1        # builds dist\2024, dist\2025, dist\2026, dist\2027
.\install.ps1      # copies into %APPDATA%\Autodesk\Revit\Addins\<version> for each installed Revit
dotnet test tests\WallSleeve.Tests   # sizing-logic tests (no Revit needed)
```

| Revit | .NET | Build |
|---|---|---|
| 2024 | .NET Framework 4.8 | `-p:RevitVersion=2024` |
| 2025, 2026 | .NET 8 | `-p:RevitVersion=2025` / `2026` |
| 2027 | .NET 10 | `-p:RevitVersion=2027` |

The Revit API is referenced from the `Nice3point.Revit.Api.*` NuGet packages, so Revit doesn't need to be installed to build.
The GitHub Actions workflow builds all four versions on every push and uploads them as a downloadable artifact.

## Code map

```
src/WallSleeve/
  App.cs                      ribbon tab and button
  Commands/WallSleeveCommand  dialog > detect > preview > place > summary
  Core/SourceCollector        host + link instances with transforms
  Core/WallClassifier         wall type > CMU / Concrete / Stud... by name and material keywords
  Core/PenetrationDetector    box pre-filter, Solid x curve intersection, face, skew, sizing
  Core/SleeveSizer            pure sizing math and rule matching (unit tested)
  Core/ExistingSleeves        rerun: New / Existing / Resize / Move / Manual / Orphan
  Core/SleevePlacer           face-based placement on host or linked faces, parameters
  Core/SharedParams           binds WS_* shared parameters
  Core/CsvExporter            Excel-ready CSV
  Settings/SleeveSettings     JSON rules file
  UI/                         WPF dialog and preview grid
tests/WallSleeve.Tests        xUnit tests for sizing and settings
```

## Known limits (v0.1)

- Only straight runs are checked (design segments and fabrication straights). Fittings, flex duct and elbows inside a wall are skipped.
- Fabrication: sizes come from the part's outside dimensions, and insulation from the part. Joint-in-wall flagging is not built yet.
- Vertical risers through walls are ignored, because they run parallel to the wall.
- Curved walls work for detection. Sleeves are placed on the curved face at the crossing point.
- Voids in the sleeve family cannot cut **linked** walls. That's a Revit limitation.
- Floors and slabs are not handled yet. A floor-sleeve mode is the natural next step.
