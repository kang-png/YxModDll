@echo off
setlocal
cd /d "%~dp0"
set "d=%~1\Human_Data\Managed"
set "c=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%d%\UnityEngine.CoreModule.dll" exit /b 1
if not exist Mono.Cecil.dll exit /b 2
powershell -NoProfile -Command "if ((Get-FileHash -LiteralPath 'Assembly-CSharp-firstpass.dll' -ErrorAction Stop).Hash -ne 'DA13644A1EC5EDD9756D0AEB7ABC8243AC5DFC0698700F13011E7FF02CD306B5') {exit 1}" || exit /b 3
"%c%" /nologo /codepage:65001 /optimize+ /target:library /nostdlib /noconfig "/r:%d%\mscorlib.dll" "/r:%d%\UnityEngine.CoreModule.dll" "/r:%d%\UnityEngine.IMGUIModule.dll" /r:Assembly-CSharp-firstpass.dll CandyPet.cs || exit /b 4
"%c%" /nologo /r:Mono.Cecil.dll PetBuild.cs || exit /b 5
PetBuild.exe || exit /b 6
if not exist out mkdir out
copy /y PetFirst.dll out\Assembly-CSharp-firstpass.dll >nul || exit /b 7
copy /y PetButtonReady.dll out\CandyPet.dll >nul || exit /b 8
"%c%" /nologo /codepage:65001 /out:YxModDll-x64.exe CandyPet.cs PetTest.cs || exit /b 9
YxModDll-x64.exe || exit /b 10
echo Built in out. No game files changed.
