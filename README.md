# LuckyCharm — Fixed Top-Right Hamsa Lanyard

![LuckyCharm screenshot](<Assets/Screenshot (266).png>)

This build matches the requested hanging behavior:

- Hamsa is the default charm.
- The lanyard's first node is permanently pinned to a fixed anchor near the top-right of the desktop.
- The transparent application window itself is never moved by dragging the charm.
- Physics runs on a fixed 240 Hz Verlet step.
- The rope is a 20-link flexible chain with gravity, damping and distance constraints.
- There is no automatic 180-degree flipping.
- Dragging pulls the lower end of the physical rope; releasing lets momentum carry it naturally.
- The rope settles instead of continuously floating from artificial wind.

## Run

```powershell
dotnet clean
dotnet restore
dotnet build -c Release
dotnet run -c Release
```

The Windows/.NET runtime is required because this is a native WPF desktop application.
