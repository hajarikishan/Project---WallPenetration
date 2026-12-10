# Sleeve families: how to build them

The add-in places two families. You can build them automatically or by hand.

## Automatic (recommended)

1. Open any project in **Revit 2024** (families saved in 2024 also open in 2025, 2026 and 2027; families saved in a newer version will not open in an older one).
2. Click **MEP Tools > Sleeves > Sleeve Families**.
3. The add-in opens Revit's `Generic Model face based.rft` template (it asks you to pick it if it can't find it), builds both families with locked reference planes and labeled dimensions, and **flex-tests** them by changing every size parameter and checking that the solid follows.
4. It saves `WS_Sleeve_Rect.rfa` and `WS_Sleeve_Round.rfa` to `%APPDATA%\WallSleeve\Families` (the folder set in the Wall Sleeves dialog) and loads them into the open project.
5. A report shows OK or FAILED for each check. If something failed, open the family and fix that part using the manual steps below.

Copy the two .rfa files into your office library or project template to share them.

## By hand

Build them once in **Revit 2024**. It takes about 15 minutes per family.

| File | Shape | Instance parameters (Length) |
|---|---|---|
| `WS_Sleeve_Rect.rfa` | Rectangular box | `Sleeve Width`, `Sleeve Height`, `Sleeve Depth` |
| `WS_Sleeve_Round.rfa` | Cylinder | `Sleeve Diameter`, `Sleeve Depth` |

The names must match the add-in settings (the "Sleeve families" box in the dialog, or `settings.json`).
You can rename them there if your office already has sleeve families with these parameters.

## How the add-in places them

- Template: **Generic Model face based**. Face-based is required because wall-hosted families cannot host on a *linked* wall.
- The family origin (where the two center reference planes cross on the host face) is placed on the point where the duct or pipe centerline meets the wall face.
- The family **X axis** runs horizontally along the wall. So `Sleeve Width` must be measured left/right in the family's Ref. Level plan view.
- The family **Y axis** is vertical on the wall. So `Sleeve Height` is measured front/back in the plan view.
- The sleeve must go **into** the host (below the Ref. Level in elevation), `Sleeve Depth` deep. The add-in sets Depth to the wall thickness, plus any "Extra depth" from the settings.
- The `WS_...` data parameters (Sleeve ID, System, Wall Type, Fire Rating and so on) are **not** needed in the family. The add-in binds them to Generic Models in the project automatically, from `WallSleeve_SharedParameters.txt`, which has fixed GUIDs so tags and schedules work in every project.

## Rectangular sleeve: step by step

1. **File > New > Family**, and pick `Generic Model face based.rft` (Imperial) or `Metric Generic Model face based.rft`.
2. Open the **Ref. Level** floor plan. You will see the host slab and two center reference planes.
3. Draw two vertical reference planes, one either side of `Center (Left/Right)`. Dimension them to each other, and add an EQ dimension through the center plane. Select the overall dimension, then in **Label** click **Create parameter**: name `Sleeve Width`, **Instance**, Length.
4. Draw two horizontal reference planes, one either side of `Center (Front/Back)`. Dimension them the same way and label the dimension `Sleeve Height` (Instance).
5. Open the **Front** elevation. Draw a horizontal reference plane **below** the Ref. Level, inside the host. Dimension it from the Ref. Level and label it `Sleeve Depth` (Instance).
6. Back in the Ref. Level plan, use **Create > Extrusion**. Draw a rectangle on the four reference planes and lock all four sides (padlocks). Finish.
7. In the Front elevation, align the extrusion's top face to the **Ref. Level** and lock it. Then align the bottom face to the **Sleeve Depth** plane and lock it.
8. Optional: give it a sleeve material (for example "Sleeve - Red") with some transparency, so it reads in coordination views.
9. Optional: if the architect owns the host model and wants the wall cut, add a **void** extrusion with the same constraints and set the family's **Cut with Voids When Loaded** on. Voids do not cut linked walls. That is a Revit limitation.
10. Flex it: open **Family Types**, try Width 21", Height 17", Depth 8", and check that everything moves.
11. Save as `WS_Sleeve_Rect.rfa`.

## Round sleeve

Same as above, with these changes:
- In step 6, draw a **circle** centered on the two center reference planes. Select its radius or diameter dimension and label it `Sleeve Diameter` (Instance). If your Revit build will not label a diameter, add a `Sleeve Radius` parameter with formula `Sleeve Diameter / 2` and label the radius instead.
- Skip steps 3 and 4.
- Save as `WS_Sleeve_Round.rfa`.

## Where to put them

Either:
- load both into your project template, or
- copy them into `families\` in this repo before running `install.ps1`. That copies them to `%APPDATA%\WallSleeve\Families`, where the add-in loads them from automatically the first time it needs them. You can change the folder in the dialog.

## Tags and schedules

Make a Generic Model tag or schedule that reads the shared parameters:
`WS_SleeveId`, `WS_System`, `WS_MepSize`, `WS_Insulation`, `WS_WallCategory`, `WS_WallType`, `WS_FireRating`, `WS_Clearance`, `WS_SourceLink`, `WS_Status`.
Load `deploy/WallSleeve_SharedParameters.txt` as the shared parameter file while you build the tag, so it uses the same GUIDs.
