# macOS port

- This directory is the native Swift/AppKit macOS application. Keep the existing Windows project working.
- Preserve the `.vsketch` JSON schema, including the numeric enum order and capitalized property names.
- All production derivatives must remain explicit analytical formulas. CoreTests uses numerical differences only as a test oracle.
- `Tests/csharp-fixtures.json` contains 180 deterministic reference systems exported by `Tools/ExportCSharpFixtures.cs` from the C# core. Regenerate it when the C# equations intentionally change; investigate disagreement rather than silently relaxing parity tolerances.
- On a Mac, run `bash macos/build.sh` from the repository root. CI builds a universal app and runs core/native-window checks on both Intel and Apple Silicon runners.
- Do not add commands that disable Gatekeeper or remove quarantine. The downloadable educational app is ad-hoc signed, without Developer ID/notarization; explain this limitation accurately.
- Generated build/ output is ignored. Do not mix the user's unrelated working changes into macOS commits.
