@echo off
rem KanKanPlus.dll build - Windows built-in csc (C# 5). usage: plus\build_plus.bat out.dll
cd /d "%~dp0"
if "%~1"=="" (echo usage: build_plus.bat out.dll & exit /b 1)
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:library /codepage:65001 /optimize+ /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /out:"%~f1" KanKanPlus.cs KanKanPlus_Docs.cs KanKanPlus_Xls.cs KanKanPlus_Check.cs KanKanPlus_Color.cs KanKanPlus_Icons.cs KanKanPlus_Search.cs ..\KanKanTabPick.cs ..\KanKanTabPickTest.cs ..\KanKanFolderWalk.cs
if errorlevel 1 (echo BUILD FAILED & exit /b 1)
echo BUILD OK: %~f1
