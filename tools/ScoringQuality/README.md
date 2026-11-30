# Scoring Quality Gate v1
Author: yunna. Scope: AnswerScoringService and existing logic tests. No package dependency: SDK Roslyn analyzers.
Build: dotnet build tools/ScoringQuality/ScoringQuality.csproj -c Release -t:Rebuild
Tests: dotnet run --project tools/ScoringQuality/ScoringQuality.csproj -c Release --no-build
Mutation: append -- --mutation-check
CA1512 is a maintainability finding, not a discovered scoring defect. It blocks only this narrow quality project to require consistent .NET 8 argument guards; other warnings are reviewed, not globally errors.
Negative check: restore the explicit negative-points if/throw in a temporary branch and rebuild; CA1512 must fail. This does not prove functional tests detect all defects.
