# Contributing to KanKan Explorer

Thanks for looking. Small, focused contributions are the easiest to review. Issues and pull requests in Korean or English are both fine.

## Reporting a problem

[Open an issue](https://github.com/bbangmioppa/kankan-explorer/issues) with: what you did, what you expected, what happened, and your Windows version. Please do not attach files or screenshots that contain personal information.

## Sending a pull request

1. Keep one pull request to one fix or feature.
2. Build with `build.bat` and make sure there are no errors.
3. Run the tests (below) and say in the description what you ran and what you checked by hand.
4. Do not add NuGet packages, SDK requirements, an installer, an administrator-rights requirement, or network code.

## Build

```bat
build.bat                        rem creates KanKan.exe and KanKanPlus.dll (no test code)
build_test.bat KanKan_test.exe   rem build with self tests - do not ship this one
```

The scripts use only the C# compiler in `%WINDIR%\Microsoft.NET`. Some warnings are expected. Check the output for `error` lines.

## Tests

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File test\run_all.ps1
```

Self tests are selected by `KANKAN_TEST_*` environment variables (see the entry points near the end of `KanKan.cs`). The runner starts them on a hidden desktop with dummy files. Not every test mode is included in the runner.

Known gap: on a fresh clone, three PDF checks in the `IDEAS:content` run fail and the `IDEAS:look` run stops early, because they expect sample PDF files that are not in this repository (passed in through `KANKAN_TEST_IDEAS_PDF` and `KANKAN_TEST_IDEAS_PDFS`).

## Code style

- C# WinForms on .NET Framework 4.
- **C# 5 syntax only.** The bundled `csc.exe` is old: no string interpolation (`$"..."`), no `?.`, no `nameof`, no expression-bodied members.
- Follow the style of the file you are editing. Comments are mostly in Korean; English comments are welcome.
- If you add a `.cs` file, add it to every build script that lists source files.
- File operations must be conservative: when unsure, do not move or delete. Never delete permanently where a recycle bin is expected.

---

## 한국어 요약

- 문제 제보: 한 일, 기대한 것, 실제로 일어난 일, Windows 버전을 적어 주세요. 개인정보가 든 파일이나 캡처는 올리지 마세요.
- 코드 제안(Pull Request): 한 번에 하나만 담고, `build.bat`으로 `KanKan.exe`와 `KanKanPlus.dll`이 만들어지는지와 시험 결과를 적어 주세요.
- C# 5 문법만 쓸 수 있어요. 외부 패키지·설치 프로그램·관리자 권한·인터넷 연결 코드는 넣지 않아요.
- 시험 코드는 `build_test.bat`으로 만든 exe에만 들어가요.
