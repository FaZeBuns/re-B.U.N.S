Run on Windows with the .NET 8 SDK:

```powershell
dotnet run --project tests/ReBuns.Regression -c Release
```

Checks update repository migration, binding warnings, and the overlay's search
window during fast movement and after a missed frame. Exits nonzero on failure.
Does not start the app, connect a controller, contact GitHub, or save user settings.
