# Project guidance

- The repository contains native Windows WPF / C# (.NET Framework 4.8) and macOS AppKit / Swift applications. Keep the offline Windows build working; follow macos/AGENTS.md for the Mac port.
- Use `./build.ps1 -Test` after changes to the solver, model, persistence or editing transactions. Close any running app before compiling.
- Keep all nine constraints. Every production Jacobian entry must be an explicit analytical derivative. Numerical differences belong only in the independent test oracle.
- Preserve transactional editing: an unsuccessful solve must not alter geometry, constraints, or undo history.
- State local-solver and numerical-rank limitations accurately; do not describe nonconvergence as a proof of inconsistency.
- Keep Russian UI text and documentation synchronized with behavior. Test mouse interaction after dynamic layout changes.
- Generated bin/obj folders are not tracked. Do not commit credentials or third-party lecture slides.
