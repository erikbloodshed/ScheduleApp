# 0013. Quality gates the build enforces

**Status:** Accepted 2026-12-29. Taken over from TinapayanMMS.

## Decision

- **No warnings**: `dotnet build --no-incremental -warnaserror` is the check.
- **Layers, data access and the wire** are checked by tests that read the assemblies.
- **Sizes**: a screen's state takes at most six things, and a Presentation file is at most 700 lines.
- **Numbers are `decimal`**: nothing turns a `double` into one, and every rounding names its `MidpointRounding`. The earlier
  app worked hours out in `double`, whose noise could put a figure that lies exactly on half a centavo on the wrong side of it.
- The lists of exceptions are empty. One isn't added to pass: the class is split.
