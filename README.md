# KanKan Explorer (`칸칸 탐색기`)

**v0.5.0** (2026-12-10)

A multi-pane file explorer for Windows built with C# WinForms. It requires no installer, no NuGet packages, and no administrator privileges—build it directly using `build.bat` with the C# compiler built into Windows. It contains no code that connects to the network, and stores its settings in a `data` folder next to the executable.

> **Language:** The user interface is available in **Korean and English**.

![KanKan Explorer main window](docs/screenshots/panes.png)

---

## What's new

See [CHANGELOG.md](CHANGELOG.md) for what changed in each version (written in Korean).

---

## Features

- **Multi-Pane & Tabs**
  - Switch between 1 to 4 panes, each with tabs (including reopening closed tabs).
  - Independent sort order per pane and highlighted border on the active pane.
  - Left folder tree supports `Ctrl` + mouse wheel font zoom.
- **Drives, Network & Archives**
  - View network drives and shared folders directly in the multi-pane layout.
  - "This PC" view with drive icons, drive types, and free-space bars.
  - Browse file listings inside `.zip` archives.
- **Organization & Quick Access**
  - Favorites, folder groups, and work sets.
  - Side panel for recently opened and received files.
- **Search & Folder Comparison**
  - PC-wide filename search and full-text search inside documents (HWP/Hangul, Word, Excel, PDF, and plain text files).
  - Filter search results and select specific folder scopes.
  - Compare two folders (`Ctrl+Shift+D`).
- **File Tools & Preview**
  - Built-in file preview with zoom and drag-to-pan.
  - Batch rename with live preview, single-step undo, and automatic memory of previous rules.
  - Find broken shortcuts.
  - Recycle Bin button in the top-right corner supporting drag-and-drop (displays a notice without deleting when used on USB or network drives without a Recycle Bin).
- **Context Menu & Creation**
  - Right-click menu includes Compress, Extract (`.zip`), Create Shortcut, Terminal, and Windows "Show more options".
  - "New" menu lists registered file types.
- **Customization & Help**
  - Skins (with clearer color distinction in dark skins and matching Windows 11 title bar color).
  - Customizable keyboard shortcuts, recommended initial setup on first launch, and Save/Cancel controls in the settings dialog.
  - `F1` help and changelog ("바뀐 내용"), with the current version displayed in the title bar.

---

## Requirements

- Windows with .NET Framework 4.x (developed on Windows 11; other versions are not verified; the title bar color following the skin works on Windows 11)
- Built-in Windows C# compiler (no NuGet, no external package manager, and no administrator privileges required)
- Works offline (contains no network-connecting code)

---

## Build & Run

1. Run `build.bat` in the repository root to compile with the built-in Windows compiler.
2. Launch the generated executable file.
3. Settings are saved automatically in the `data` folder next to the `.exe` file.

---

## Language

- The UI is available in **Korean and English**: menus, buttons, settings, messages, the status bar, tooltips and the `F1` guide.
- If the Windows display language is not Korean, KanKan starts in English. You can also choose Auto, Korean or English in the settings (Appearance → Language). Restart KanKan to apply.
- The changelog and some messages are still in Korean.
- To change an English text yourself, put a `data\lang\en.tsv` file next to the executable (same format as `lang_en.tsv`). Pull requests that improve the translation are welcome.

---

## License

[MIT License](LICENSE)

---
---

# 칸칸 탐색기 (KanKan Explorer)

**v0.5.0** (2026-12-10)

Windows용 여러 칸 파일 탐색기입니다. C# WinForms로 만들었으며, 별도 설치 프로그램이나 NuGet, 관리자 권한 없이 Windows에 기본으로 들어 있는 컴파일러로 `build.bat`만 실행해 바로 빌드할 수 있습니다. 네트워크에 연결하는 코드가 없으며, 모든 설정은 실행 파일(`.exe`) 옆 `data` 폴더에 저장됩니다.

> **언어 안내:** 프로그램 화면은 **한국어와 영어**를 지원합니다.

![칸칸 탐색기 메인 화면](docs/screenshots/panes.png)

---

## 바뀐 내용

판마다 바뀐 점은 [CHANGELOG.md](CHANGELOG.md)에 적혀 있어요.

---

## 기능

- **여러 칸과 탭**
  - 1~4칸 분할 화면과 탭 기능(닫은 탭 다시 열기 포함)을 지원합니다.
  - 칸마다 정렬 기준을 따로 설정할 수 있고, 현재 칸의 테두리가 강조됩니다.
  - 왼쪽 폴더 목록에서 `Ctrl`+마우스 휠로 글자 크기를 키우거나 줄일 수 있습니다.
- **드라이브·네트워크·압축 파일**
  - 네트워크 드라이브와 공유 폴더도 칸칸 화면에서 바로 엽니다.
  - '내 PC' 목록에서 아이콘, 드라이브 종류, 남은 용량 막대를 한눈에 볼 수 있습니다.
  - `.zip` 압축 파일 안의 목록을 탐색기 안에서 바로 확인합니다.
- **즐겨찾기와 빠른 접근**
  - 즐겨찾기, 폴더 묶음, 작업 세트를 저장해 두고 불러옵니다.
  - 최근 연 파일과 받은 파일을 모아 보는 옆 패널을 제공합니다.
- **검색과 폴더 비교**
  - PC 전체 파일 이름 검색과 문서(한글·워드·엑셀·PDF·글 파일) 안 글자 검색을 지원합니다.
  - 검색 창 필터와 검색할 폴더 범위 선택이 가능합니다.
  - 두 폴더 비교(`Ctrl+Shift+D`)로 차이를 확인합니다.
- **파일 도구와 미리보기**
  - 파일 미리보기 창에서 화면 확대와 끌기(이동)를 지원합니다.
  - 이름 한꺼번에 바꾸기(미리보기, 한 번에 되돌리기, 지난번 규칙 기억)를 제공합니다.
  - 깨진 바로 가기를 찾아 정리할 수 있습니다.
  - 창 오른쪽 위 휴지통 단추로 파일을 끌어다 버릴 수 있습니다(휴지통이 없는 USB나 네트워크 드라이브에서는 바로 지우지 않고 안내 알림을 띄웁니다).
- **오른쪽 클릭 메뉴와 새로 만들기**
  - 오른쪽 클릭 메뉴에서 압축하기, 압축 풀기(`.zip`), 바로 가기 만들기, 터미널 열기, Windows 메뉴 더 보기를 쓸 수 있습니다.
  - [새로 만들기] 메뉴에 Windows에 등록된 파일 형식을 표시합니다.
- **꾸미기·설정·도움말**
  - 스킨 바꾸기(어두운 스킨 색 구분 및 Windows 11 창 제목 줄 색 연동)와 단축키 바꾸기를 지원합니다.
  - 처음 실행 시 추천 설정을 안내하며, 설정 창에서 저장 또는 취소를 선택할 수 있습니다.
  - 제목 줄 버전 표시, `F1` 도움말, 도움말 안의 '바뀐 내용' 보기를 제공합니다.

---

## 요구사항

- Windows (창 제목 줄 색 연동은 Windows 11에서 동작)
- Windows 기본 내장 C# 컴파일러 (별도 설치, NuGet, 관리자 권한 불필요)
- 오프라인 동작 (네트워크에 연결하는 코드 없음)

---

## 빌드·실행

1. 저장소 폴더에서 `build.bat`를 실행하면 Windows 기본 컴파일러로 빌드됩니다.
2. 만들어진 실행 파일(`.exe`)을 실행합니다.
3. 설정 파일은 `.exe` 옆의 `data` 폴더에 저장됩니다.

---

## 언어

- 화면은 **한국어와 영어**를 지원합니다(메뉴·단추·설정·메시지·상태줄·설명 풍선·`F1` 사용법).
- Windows 표시 언어가 한국어가 아니면 처음부터 영어로 뜹니다. 설정 → 모양 → 언어에서 자동·한국어·English를 고를 수 있고, 다시 켜면 적용됩니다.
- '바뀐 내용' 글과 일부 안내 문장은 아직 한국어입니다.
- 영어 글자는 실행 파일 옆 `data\lang\en.tsv`로 직접 고칠 수 있습니다. 번역을 다듬는 PR을 환영합니다.

---

## 라이선스

[MIT 라이선스](LICENSE)
