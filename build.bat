@echo off
rem KanKan Explorer build - uses the C# compiler that ships with Windows (.NET Framework 4)
rem usage: build.bat [out.exe] - release build without self-test code (tests: build_test.bat)
cd /d "%~dp0"
set "OUT=KanKan.exe"
if not "%~1"=="" set "OUT=%~1"
for %%I in ("%OUT%") do set "OUT_DIR=%%~dpI"
set CSC_DIR=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist "%CSC_DIR%\csc.exe" set CSC_DIR=%WINDIR%\Microsoft.NET\Framework\v4.0.30319
set CSC=%CSC_DIR%\csc.exe
set WPF=%CSC_DIR%\WPF
"%CSC%" /nologo /target:winexe /codepage:65001 /optimize+ /define:SHARE /reference:System.IO.Compression.dll /reference:System.Xaml.dll /reference:"%WPF%\WindowsFormsIntegration.dll" /reference:"%WPF%\PresentationFramework.dll" /reference:"%WPF%\PresentationCore.dll" /reference:"%WPF%\WindowsBase.dll" /win32icon:kankan.ico /resource:CHANGELOG.md,CHANGELOG.md /out:"%OUT%" KanKan.cs KanKanTools.cs KanKanLaunch.cs KanKanRename.cs KanKanFileOpsShell.cs KanKanCompare.cs KanKanHelp.cs KanKanWorkSets.cs KanKanDownload.cs KanKanToday.cs KanKanKeys.cs KanKanMoved.cs KanKanFonts.cs KanKanMotion.cs KanKanFxBd.cs KanKanFxReveal.cs KanKanFxSink.cs KanKanBundles.cs KanKanDocText.cs KanKanContentUi.cs KanKanZipPeek.cs KanKanZipWork.cs KanKanFileBasket.cs KanKanShellMenu.cs KanKanNewMenu.cs KanKanSearchUi.cs KanKanSearchPlaces.cs KanKanFolderWalk.cs KanKanBroken.cs KanKanWelcome.cs KanKanSort.cs KanKanDesign.cs KanKanSkinPicker.cs KanKanSkinMotion.cs KanKanMerge10.cs KanKanTabPick.cs KanKanVersion.cs KanKanLang.cs KanKanDashboard.cs KanKanLayout.cs KanKanPreviewPages.cs KanKanDashA.cs KanKanPdfMerge.cs KanKanBundle864.cs common-ui\PhoneUi.cs
if errorlevel 1 (echo BUILD FAILED & exit /b 1)
echo BUILD OK: %OUT%
call "%~dp0plus\build_plus.bat" "%OUT_DIR%KanKanPlus.dll"
if errorlevel 1 (echo PLUS BUILD FAILED & exit /b 1)
