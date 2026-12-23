# Run in Git Bash from this folder. Writes "../Gopher plus.exe" and, in the folder $OUT, the tests.
F=C:/Windows/Microsoft.NET/Framework64/v4.0.30319; CSC=/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe
R="-nologo -optimize -codepage:65001 -lib:$F/WPF -r:PresentationFramework.dll -r:PresentationCore.dll -r:WindowsBase.dll -r:System.Xaml.dll -r:System.Core.dll -r:Microsoft.CSharp.dll -r:System.Windows.Forms.dll -r:System.Drawing.dll -resource:Window.xaml,Window.xaml -resource:SDL3.dll,SDL3.dll -win32icon:app.ico -win32manifest:app.manifest"
OUT=${OUT:-$(cygpath -m "$TEMP")/gopher-plus-tests}; mkdir -p "$OUT"; cp SDL3.dll "$OUT/"
export MSYS_NO_PATHCONV=1; SRC="Program.cs Engine.cs Extra.cs Keyboard.cs Window.cs"
$CSC $R -target:exe -define:TEST -main:Tests "-out:$OUT/test.exe" $SRC Test.cs && $CSC $R -target:winexe "-out:${EXE:-../Gopher plus.exe}" $SRC
