cd /c/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper || exit 1
dotnet test tests/GuitarProWizard.Tests -c Debug --no-build --filter "FullyQualifiedName~UndoTests"; code=$?; echo "TEST C exit $code"; exit $code
