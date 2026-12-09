@echo off
rem KanKan test build (self tests included) - never ship this exe. usage: build_test.bat out.exe
cd /d "%~dp0"
if "%~1"=="" (echo usage: build_test.bat out.exe & exit /b 1)
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /codepage:65001 /optimize+ /define:KANKAN_TESTS /define:SHARE /reference:System.IO.Compression.dll /reference:Microsoft.CSharp.dll /win32icon:kankan.ico /resource:CHANGELOG.md,CHANGELOG.md /resource:lang_en.tsv,lang_en.tsv /out:%1 KanKan.cs KanKanTools.cs KanKanLaunch.cs KanKanRename.cs KanKanCompare.cs KanKanHelp.cs KanKanWorkSets.cs KanKanDownload.cs KanKanToday.cs KanKanKeys.cs KanKanTodayTest.cs KanKanMotionTest.cs KanKanSpeedTest.cs KanKanMoved.cs KanKanFonts.cs KanKanMotion.cs KanKanBundles.cs KanKanDocText.cs KanKanContentUi.cs KanKanZipPeek.cs KanKanZipWork.cs KanKanShellMenu.cs KanKanNewMenu.cs KanKanSearchUi.cs KanKanBroken.cs KanKanWelcome.cs KanKanSort.cs KanKanDesign.cs KanKanIdeasTest.cs KanKanIdeasContentTest.cs KanKanIdeasZipTest.cs KanKanIdeasBrokenTest.cs KanKanIdeasWelcomeTest.cs KanKanIdeasSortTest.cs KanKanDesignTest.cs KanKanPreviewTest.cs KanKanMenuTest.cs KanKanSkinTextTest.cs KanKanNewMenuTest.cs KanKanDesktop6Test.cs KanKanVersion.cs KanKanVersionTest.cs KanKanLangTest.cs KanKanLang.cs common-ui\PhoneUi.cs
if errorlevel 1 (echo BUILD FAILED & exit /b 1)
echo BUILD OK: %1
