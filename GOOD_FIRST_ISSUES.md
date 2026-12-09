# Good first issues (KanKan Explorer)

Each item points at real code. [Open an issue](https://github.com/bbangmioppa/kankan-explorer/issues) before you start so two people do not do the same work.

## 1. Let users choose protected folders

- Where: `KanKanTools.cs` (`ProtectedFolders.IsBlocked`), settings dialog in `KanKan.cs`, `KanKanRename.cs` (`ProtectReason`)
- Task: The hook exists but only blocks an empty path. Add a setting with a list of folders where photo sorting and batch rename are refused.
- Done when: a folder on the list, and anything inside it, cannot be renamed or sorted, with a test.

## 2. Remove the unused `leaving` field

- Where: `KanKanMotion.cs` (`FxToast`)
- Task: The compiler reports it is assigned but never read. Remove it or use it.
- Done when: warning CS0414 is gone.

## 3. Let the tests skip real drives

- Where: `KanKan.cs` (`SlowTest.LocalDrivesOnly`), `KanKanTodayTest.cs`
- Task: The flag is read by a test but nothing sets it. Set it from a `KANKAN_TEST_*` environment variable and use it in `test/run_all.ps1`.
- Done when: the test can run without touching other drives.

## 4. Quiet the "never assigned" compiler warnings

- Where: `KanKanToday.cs`, `KanKanFonts.cs`, `KanKanRename.cs`, `KanKanMotion.cs`
- Task: Give the test-only fields explicit default values.
- Done when: `build.bat` prints no CS0649 warnings.

## 5. Translate the remaining Korean text

- Where: `lang_en.tsv`, `KanKanLang.cs` (`L.T`, `L.F`), `CHANGELOG.md`
- Task: Some messages still show in Korean when the UI is set to English. Wrap one group of them and add the English lines.
- Done when: that group shows in English and the Korean UI text is unchanged.

## 6. Move one dialog out of `KanKan.cs`

- Where: `KanKan.cs` (about 19,000 lines), `build.bat`, `build_test.bat`
- Task: Pick one self-contained class and move it to its own file. No behaviour change.
- Done when: both builds succeed and the self tests give the same result.

## 7. Give every self test the same summary line

- Where: `KanKan*Test.cs`, `test/run_all.ps1`
- Task: Each test writes its own result format, so the runner has to guess. Make them all end with one `passed N / failed N` line and a matching exit code.
- Done when: the runner reads one format only.

## 8. Make the PDF content test create its own sample PDFs

- Where: `KanKanIdeasContentTest.cs` and `KanKanPreviewTest.cs` (look for `KANKAN_TEST_IDEAS_PDF`)
- Task: Three content-search checks and the whole preview `look` test need sample PDF files that are not in the repository. Generate small PDFs inside the test (one with Korean text, one password protected, one broken, one picture only), or skip those checks with a clear message.
- Done when: `testun_all.ps1 -Only IDEAS` has no PDF failures on a fresh clone.

---

## 한국어 요약

1. 보호 폴더를 설정에서 고르게 하기
2. 안 쓰는 leaving 칸 지우기
3. 시험이 진짜 드라이브를 안 건드리게 하는 스위치 연결
4. 컴파일러 경고 줄이기
5. 아직 한국어로 남은 글 영어로 옮기기
6. KanKan.cs에서 창 하나를 새 파일로 나누기
7. 시험 결과 형식을 하나로 맞추기
8. PDF 안 글 찾기 시험이 예제 PDF를 스스로 만들게 하기
