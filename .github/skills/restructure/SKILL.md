---
name: restructure
description: Reorganize code into focused namespaces and folders while preserving intended module boundaries and public APIs.
---

# Restructure

Use this skill when asked to reorganize types, namespaces, or source folders without changing behavior.

## Goal

Group implementation by cohesive responsibility while preserving runtime behavior and the intended visibility boundary. A namespace or folder move does not, by itself, improve encapsulation.

## Workflow

1. **Resolve scope once.** Identify the requested project/module and whether the user authorized changes visible outside it.
   If the request is clear, proceed with a bounded grouping proposal; do not ask again about decisions the user has already made.
   Ask only when plausible choices would change the public contract or materially different module boundaries.
2. **Inspect boundaries.** Read the project and its callers/tests. Check public/protected types and signatures, public API checks, `InternalsVisibleTo` friends, target frameworks and conditional branches, partial/generated code, and reflection, serialization, configuration, or DI name usage.
3. **Map responsibilities.** Identify a small number of cohesive groups from the code's actual responsibilities and dependencies.
   Keep a stable public facade at its current namespace when external compatibility is required.
   Avoid namespaces for isolated types, generic buckets such as `Common` or `Helpers`, and splits that merely mirror filenames.
4. **Preserve visibility.** By default, keep public/protected fully qualified names, signatures, nullability, and behavior unchanged.
   Move internal implementation types only when every friend assembly that binds to them can be updated.
   If a friend is outside the workspace or a public identity must change, stop and follow the compatibility workflow instead of claiming the move is invisible.
5. **Move semantically.** Use IDE/Roslyn or language-server refactorings when available. Otherwise, make the smallest compiler-checked namespace and path edits, update imports and in-workspace friend references, and never edit generated output.
   - Include every associated unit, integration, architecture, and public-surface test project in scope.
   - For a type moved into a subnamespace, move its associated test source and namespace to the matching responsibility folder and namespace.
   - Move shared test helpers only when their ownership changes; otherwise update their imports while preserving their existing namespace.
6. **Keep the design discoverable.** Preserve clear entry points and explicit imports. Do not add broad global usings or compatibility wrappers solely to conceal a namespace move.
7. **Validate and document.** Build and run the narrowest relevant tests for every target framework, including tests moved with the implementation. Run architecture/public-surface checks that guard the boundary, inspect the final diff, and update directly related architecture documentation.

## Public-boundary decision

- Namespace layout and API width are distinct: moving an internal type changes its metadata name but not the supported public API; moving a public type changes its fully qualified identity.
- When asked for a restructure with no externally visible changes, keep public types in their existing namespaces and organize internal implementation behind them.
- `InternalsVisibleTo` makes internal names visible to those friend assemblies. Treat in-repository test friends as callers to migrate and validate; do not assume an out-of-repository friend can be updated.
- Do not use sub-namespaces as a substitute for `internal`, `private`, or module-level boundaries.

## Stop conditions

- The requested grouping cannot be achieved without changing a public contract the user asked to preserve.
- An internal friend outside the workspace binds to a type being moved and there is no safe compatibility shape.
- Runtime behavior depends on an uncovered reflection, serialization, configuration, or generated-code name.
- The proposed split would create more indirection than useful responsibility boundaries.
