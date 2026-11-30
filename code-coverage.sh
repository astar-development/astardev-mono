#!/usr/bin/env bash
set -euo pipefail

find . -type d -name TestResults -not -path '*/node_modules/*' -exec rm -rf {} +
rm -rf CoverageReport

dotnet clean --nologo
dotnet build --no-restore --nologo

testExitCode=0
dotnet test --no-build --results-directory TestResults --coverage --coverage-output-format cobertura || testExitCode=$?

reportgenerator -reports:**/TestResults/**/*.cobertura.xml -targetdir:CoverageReport

if [[ "$testExitCode" -eq 0 || "${COVERAGE_IGNORE_TEST_FAILURES:-0}" == "1" ]]; then
  case "$(uname -s)" in
    Darwin) open CoverageReport/index.html ;;
    MINGW*|MSYS*|CYGWIN*) cmd.exe /c start "" "$(cygpath -w "$PWD/CoverageReport/index.html")" ;;
    *) xdg-open CoverageReport/index.html ;;
  esac
fi

if [[ "${COVERAGE_IGNORE_TEST_FAILURES:-0}" == "1" ]]; then
  exit 0
fi

exit "$testExitCode"
