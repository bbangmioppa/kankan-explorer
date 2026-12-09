@echo off
rem KanKan Explorer build - uses the C# compiler that ships with Windows (.NET Framework 4)
rem usage: build.bat [out.exe] - release build without self-test code (tests: build_test.bat)
cd /d "%~dp0"
set "OUT=KanKan.exe"
if not "%~1"=="" set "OUT=%~1"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /codepage:65001 /optimize+ /reference:System.IO.Compression.dll /win32icon:kankan.ico /resource:CHANGELOG.md,CHANGELOG.md /resource:lang_en.tsv,lang_en.tsv /define:SHARE /out:"%OUT%" KanKan.cs KanKanTools.cs KanKanLaunch.cs KanKanRename.cs KanKanCompare.cs KanKanHelp.cs KanKanWorkSets.cs KanKanDownload.cs KanKanToday.cs KanKanKeys.cs KanKanMoved.cs KanKanFonts.cs KanKanMotion.cs KanKanBundles.cs KanKanDocText.cs KanKanContentUi.cs KanKanZipPeek.cs KanKanZipWork.cs KanKanShellMenu.cs KanKanNewMenu.cs KanKanSearchUi.cs KanKanBroken.cs KanKanWelcome.cs KanKanSort.cs KanKanDesign.cs KanKanVersion.cs KanKanLang.cs common-ui\PhoneUi.cs
if errorlevel 1 (echo BUILD FAILED & exit /b 1)
echo BUILD OK: %OUT%
