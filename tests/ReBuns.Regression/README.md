Run on Windows with the .NET 8 SDK:

```powershell
dotnet run --project tests/ReBuns.Regression -c Release
```

Checks update repository migration and binding warnings. Exits nonzero on failure.
Does not start the app, connect a controller, contact GitHub, or save user settings.
