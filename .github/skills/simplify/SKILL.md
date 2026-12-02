---
name: simplify
description: Reduce complexity in C# classes without changing public behavior or caller-visible interfaces. Use when asked to simplify, clean up, extract methods or classes, or reduce a class's complexity.
---

# Simplify

Simplify C# code through behavior-preserving structural changes.

## Goal

Make the class easier to read and reason about while preserving:

- Public and protected APIs
- Nullability annotations
- Exception behavior
- Ordering and timing of work
- Dependency resolution and side effects
- Reflected or serialized names
- Existing test behavior

Do not add capabilities or fix bugs. If simplification reveals a behavior change, stop and report it rather than changing behavior.

## Workflow

1. Inspect the class, its direct callers, and relevant tests.
2. Identify one or two narrow responsibilities that can be separated.
3. Check the public surface before editing. Keep public and protected declarations unchanged.
4. Extract private methods first. Extract private or internal classes only when a responsibility has meaningful state or dependencies.
5. Prefer names based on responsibility, not implementation mechanics.
6. Preserve evaluation order, collection sizes, async behavior, and resource lifetime.
7. Follow the applicable `.editorconfig` and existing naming conventions; private fields, including `static readonly` fields, are not constants.
8. Build the smallest relevant project and run the relevant tests.

## Safe extraction patterns

- Move setup, validation, mapping, logging, or lifecycle work into private methods.
- Split a long method into clearly named phases.
- Move cohesive state and behavior into a private nested or internal class.
- Consolidate repeated resolution or disposal code only when all inputs and ordering remain identical.
- Leave framework lifecycle overrides and public entry points intact.
- For dependency-injection registration phases, prefer private methods that return the same `IServiceCollection` and chain registrations fluently when that makes the phase order easier to see. Keep registration order unchanged, and leave intervening imperative work such as loops in place.

## Avoid

- Renaming public, protected, serialized, reflected, DI-configured, or externally observed symbols.
- Adding public wrappers or changing method signatures.
- Moving composition logic outside the application root.
- Creating generic "Common", "Shared", "Helpers", "Utilities", or "Models" types.
- Combining unrelated responsibilities to make line counts smaller.
- Mixing refactoring with bug fixes or feature changes.

## Boundary check

Before editing, determine whether the change affects:

- Public or protected members
- Internals exposed through `InternalsVisibleTo`
- Multiple target frameworks
- Partial or generated code
- Reflection, serialization, DI, configuration, or P/Invoke

For these boundaries, preserve the existing external contract and use the repository's compatibility mechanisms. Do not claim equivalence if runtime behavior is untested.

## Validation

Use the smallest build and test commands that cover the affected project. Report the exact commands and results. A green build with no relevant test run is not sufficient for code that has behavioral impact.
