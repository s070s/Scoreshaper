cd /c/Users/GS/Desktop/Dev/ScoreShaper/ScoreShaper || exit 1
dotnet test tests/GuitarProWizard.Tests -c Debug --no-build --filter "FullyQualifiedName~SelectAllAndMoveOneGridStep|FullyQualifiedName~FortyThousandSelectedBeats"; code=$?; echo "ALONE exit $code"; exit $code
