cd /c/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper || exit 1
rm -f /tmp/claude/ss-joined-built
dotnet build tests/GuitarProWizard.Tests -c Debug; code=$?; echo "BUILD exit $code"; [ $code -eq 0 ] || exit 1
date > /tmp/claude/ss-joined-built
dotnet test tests/GuitarProWizard.Tests -c Debug --no-build --filter "FullyQualifiedName!~UndoTests&FullyQualifiedName~GuitarProWizard.Tests.Editing"; code=$?; echo "TEST A exit $code"; exit $code
