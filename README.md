# Happy Fusang

Wrap a custom image around the white ball above Fusang in the Eigong arena.

## Choose an image

1. Install the built `HappyFusang.dll` in `BepInEx/plugins/HappyFusang/`.
2. Put PNG or JPG files in `BepInEx/plugins/HappyFusang/Images/`. The mod creates this folder on its first launch if it can.
3. Launch Nine Sols and press **F9** to open the image selector.
4. Choose a file. The image is applied immediately if the ball is loaded, or when the arena loads.

Press **Refresh** in the selector after adding files while the game is running. The selection is saved in `BepInEx/config/com.happyfusang.smiley.cfg`. You can also set `General.ImagePath` there to an absolute path or a path relative to the DLL.

The mod projects the image onto each sphere using its UV layout and aligns it with the game camera. The image is upright on the visible face and mirrored around the back. The projection updates as the camera direction changes. The replacement uses an unlit material so the image remains visible.

## Build

Set `NineSolsPath` in `Source/ExampleMod.csproj` to the game installation, then run

```sh
dotnet build -p:UseSharedCompilation=false
```

The DLL is in `Source/bin/Debug/netstandard2.1/`.

## Target and diagnostics

The default target is the `STGiantBall/Ball` parent. Both `WhiteBall` and `Mesh_WhiteBall` receive the image. The scene filter and hierarchy suffix can be changed in the config. Press **F8** in the arena to log matching mesh paths to `BepInEx/LogOutput.log` if the target is not found. The scene filter may be left empty to search all loaded scenes.

Both spheres share the original material. The visual result still needs in-game verification.



