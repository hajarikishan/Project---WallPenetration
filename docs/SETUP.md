# Setup guide: Wall Penetration add-in

Pick the path you need:

- **A. Just use it in Revit** (no Visual Studio): about 5 minutes.
- **B. Build, change and debug it in Visual Studio**: about 30 minutes the first time.

---

## A. Install the ready-made add-in (no Visual Studio)

1. Open the repo on GitHub, then click the **Actions** tab, then the newest run with a green ✔.
2. At the bottom, under **Artifacts**, download **WallPenetration-addin** and unzip it. You need to be signed in to GitHub.
3. **Close Revit.**
4. Open File Explorer, paste `%APPDATA%\Autodesk\Revit\Addins\2024` into the address bar, and press Enter.
   Use `2025`, `2026` or `2027` for other versions.
5. From the unzipped `2024` folder, copy these two items into that Addins folder:
   - `WallPenetration.addin`
   - the `WallPenetration` folder
6. Start Revit 2024. When it asks about the add-in, click **Always Load**.
7. Check that a **MEP Tools** tab appears with **Find Clashes** and **Place Sleeves**.

To remove the add-in, delete those two items from the Addins folder.

---

## B. Visual Studio setup (build it yourself)

### 1. Install the tools (one time)

| Tool | Version | Why |
|---|---|---|
| **Visual Studio 2022 Community** (free) | 17.8 or newer | Builds Revit 2024, 2025, 2026 |
| **Visual Studio 2026** | any | Only if you need **Revit 2027** (.NET 10) |
| **Git for Windows** | any | Visual Studio's Git uses it |

In the Visual Studio Installer, tick the workload **.NET desktop development**. Nothing else is required.
On the **Individual components** tab, also make sure **.NET Framework 4.8 targeting pack** is ticked. It's needed for Revit 2024 and is usually ticked already.

### 2. Get the code

1. Start Visual Studio and choose **Clone a repository**.
2. Repository location: `https://github.com/hajarikishan/Project---WallPenetration`
3. Path: for example `C:\Dev\WallPenetration`. Click **Clone**.
4. Sign in to GitHub if asked. The repo is private.
5. When it opens, double-click **WallPenetration.sln** in Solution Explorer. Or use **File > Open > Project/Solution**.

In Solution Explorer you'll see:

```
Solution 'WallPenetration'
  Solution Items        README, SETUP, build/install scripts
  WallPenetration       <- the add-in
  WallPenetration.Tests <- sizing tests
```

### 3. Choose your Revit version

On the toolbar there's a dropdown that says **Debug R24**. That's the Solution Configuration.

| Pick | Builds for |
|---|---|
| **Debug R24** | Revit 2024 (default) |
| Debug R25 | Revit 2025 |
| Debug R26 | Revit 2026 |
| Debug R27 | Revit 2027 (Visual Studio 2026 only) |

Use **Debug** while you work. Use **Release** only for builds you hand out (`build.ps1` does that for you).

### 4. Build

1. **Close Revit.** Revit locks the add-in DLL while it's running.
2. Use **Build > Build Solution** (Ctrl+Shift+B).
3. The first build downloads the Revit API from NuGet, so it takes a minute.
4. The **Output** window should end with:
   ```
   Wall Penetration deployed to C:\Users\<you>\AppData\Roaming\Autodesk\Revit\Addins\2024
   ========== Build: 2 succeeded, 0 failed ==========
   ```

A **Debug build installs itself into Revit automatically**, so you don't need to copy anything.

### 5. Run and debug in Revit (F5)

1. In Solution Explorer, right-click **WallPenetration** and choose **Set as Startup Project**. Do this once.
2. Next to the green ▶ button on the toolbar, pick **Revit 2024**. It should match your configuration (R24 goes with Revit 2024).
3. Press **F5**. Revit starts with the add-in loaded. Click **Always Load** the first time.
4. Set a breakpoint, for example in `src/WallPenetration/Core/PenetrationDetector.cs` in the `Run` method, then click **Find Clashes** in Revit. Visual Studio stops on your breakpoint.
5. To try a change: stop debugging (Shift+F5, which closes Revit), edit the code, and press F5 again.

If Revit is installed somewhere other than `C:\Program Files\Autodesk\Revit 2024\`, change the path in `src/WallPenetration/Properties/launchSettings.json`.

### 6. Run the tests

Use **Test > Run All Tests**. They check the sleeve sizing, for example 18x14 + 1" insulation = 21x17, and don't need Revit.

### 7. Build every version for others

In PowerShell, in the repo folder:

```powershell
.\build.ps1                 # Release builds into .\dist\2024 ... \2027
.\build.ps1 -Versions 2024  # just one version
.\install.ps1               # copy .\dist into Revit's Addins folders on this PC
```

On another PC, give them the `dist\<version>` folder and follow section A, steps 3 to 7.

---

## How it fits together (for when you change code)

| You want to change... | Look in |
|---|---|
| Ribbon tab and buttons | `src/WallPenetration/App.cs` |
| What runs when a button is clicked | `src/WallPenetration/Commands/` |
| Which walls and links are read, crossing detection, perpendicular filter | `Core/SourceCollector.cs`, `Core/PenetrationDetector.cs` |
| Wall type matching (CMU, Concrete, Stud...) | `Core/WallClassifier.cs`, plus the keywords in the dialog |
| Sleeve size math and clearance rules | `Core/SleeveSizer.cs` (with tests) |
| Placing sleeves and writing parameters | `Core/SleevePlacer.cs`, `Core/SharedParams.cs` |
| Dialog and result grid | `src/WallPenetration/UI/` |
| Default settings | `src/WallPenetration/Settings/SleeveSettings.cs` |

How Revit finds the add-in: Revit reads every `.addin` file in `%APPDATA%\Autodesk\Revit\Addins\<version>\`.
`WallPenetration.addin` tells Revit to load `WallPenetration\WallPenetration.dll` and run the class `WallPenetration.App`, which creates the ribbon buttons.

---

## Troubleshooting

| Problem | Fix |
|---|---|
| Build error: *"file is locked by Revit.exe"* / *"cannot copy WallPenetration.dll"* | Close Revit, then build again. |
| Build error mentioning **net10.0** | You picked R27 in Visual Studio 2022. Pick R24, R25 or R26, or use Visual Studio 2026. |
| Build error: *reference assemblies for .NETFramework,Version=v4.8 not found* | In the Visual Studio Installer, go to **Individual components** and tick **.NET Framework 4.8 targeting pack**. |
| No **MEP Tools** tab in Revit | Check that `WallPenetration.addin` and the `WallPenetration` folder are in `%APPDATA%\Autodesk\Revit\Addins\<your version>`, and that the version matches the configuration you built. |
| Revit shows *"could not load add-in"* | Wrong version folder. An R24 build only works in Revit 2024. |
| F5 starts the wrong Revit, or nothing | Pick the matching profile next to ▶ (Revit 2024 for R24), or fix the path in `launchSettings.json`. |
| Breakpoints show *"will not be hit"* | You're on a Release configuration. Switch to Debug R24, rebuild, and press F5 again. |
| **Find Clashes** finds 0 walls | Tick the linked ARCH/STR models under **Walls** in the dialog, and check that those links are loaded in Revit. |
| Many walls listed as **Other** | Their type names don't match the keywords. Add a keyword in the **Wall types** table, for example "CMU" or "Gyp", and click **Save settings**. |
