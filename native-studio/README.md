# VCVH Studio Art — Native Edition

Windows .NET 8 / WPF edition of the studio. The existing functional application has
been adapted and rebranded; the original copyright and third-party notices are
preserved in LICENSE and THIRD_PARTY_NOTICES.txt.

Source baseline: https://github.com/AmidoriA/master-duel-modding/tree/39e79072951166c395d7cd166c530c0b84b552e3

Build: dotnet build VCVH.sln -c Release
Test: dotnet test VCVH.sln -c Release
Run: dotnet run --project src/VCVH.Desktop -c Release

This migration branch is not a validated production release. The existing Python
updater is not compatible with the native edition yet. Keep the release folder
together, including the catalog, class database, frames, locales and notices.
Do not migrate or delete existing user data automatically.
