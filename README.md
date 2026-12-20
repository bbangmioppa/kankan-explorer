# 칸칸 탐색기 (KanKan Explorer)

**한글(HWP) 파일 속 글자까지 찾는 탐색기**

**v1.10.4** (2026-12-20) · Windows용 여러 칸 파일 탐색기 (설치 불필요 · 오프라인 동작 · MIT 라이선스)

---

## 바로 쓰기 (3단계)

1. **내려받기**: [Releases](https://github.com/bbangmioppa/kankan-explorer/releases)에서 최신 `kankan-explorer-v1.10.4-win-x64.zip`을 내려받습니다.
2. **압축 풀기**: 바탕화면이나 문서 폴더 등 쓰기 가능한 새 폴더에 압축을 모두 풉니다.
3. **실행**: 풀린 폴더 안의 `KanKan.exe`를 두 번 눌러 실행합니다.

> - 별도 설치 프로그램이나 관리자 권한이 필요 없고, 인터넷에 연결하는 코드가 없습니다.
> - 모든 설정은 `KanKan.exe` 옆의 `data` 폴더에 저장됩니다. 지울 때는 창을 닫고 폴더를 통째로 삭제하면 됩니다.
> - 전자 서명이 없어 Windows SmartScreen 경고가 뜰 수 있습니다. 이 경우 **[추가 정보] → [실행]**을 눌러 켤 수 있습니다.
> - **화면 언어**: 한국어 전용입니다(v1.9.7에서 영어판·다국어 기능을 제거하고 한국어 화면만 유지합니다).

![칸칸 탐색기 화면](docs/screenshots/panes.png)

---

## 주요 기능

- **한글(HWP·HWPX) 및 문서 속 글자 검색**
  - 파일 이름 검색(지금 폴더 · 폴더 고르기 · PC 전체)과 함께 **한글(`.hwp`, `.hwpx`), 워드(`.docx`), 엑셀(`.xlsx`), PDF, 텍스트 파일 안의 글자**까지 바로 찾습니다.
  - 자주 찾는 **고정 폴더**와 건너뛸 **제외 폴더**를 지정할 수 있습니다.
  - 주소줄에 이름 일부를 입력해 현재 폴더에서 바로 거를 수 있습니다.
- **4칸 대시보드 · 여러 칸 · 탭**
  - 1~4칸 분할 화면과 탭(여러 탭 선택·이동, 고정 탭 빼고 모두 닫기, 닫은 탭 `Ctrl+Shift+T` 복원)을 지원합니다.
  - `Ctrl+B`로 왼쪽 서랍(즐겨찾기·자주 쓰는 폴더·드라이브 용량 막대·폴더 나무)을 접거나 펼 수 있고, `Tab` / `Shift+Tab`으로 칸 사이를 이동합니다.
  - 4칸 대시보드에서도 칸마다 색 띠로 구분되며, `[설정 ▾] › 화면 꾸미기…`에서 윗줄과 서랍 구성을 원하는 대로 배치할 수 있습니다.
  - 사람 눈에 맞는 자연 이름순 정렬(`1, 1-1, 2, 10`)과 칸별 독립 정렬을 지원합니다.
- **빠른 내장 미리보기**
  - 파일에 한 번만 클릭해도 오른쪽·왼쪽·아래·따로 창에서 바로 미리 봅니다.
  - 한글(`.hwp`, `.hwpx`) 글자 미리보기, 엑셀(`.xlsx` 시트 넘기기 · `.xls` 표 미리보기), 워드(`.docx`·`.doc`), 오픈 문서(`.odt`·`.ods`·`.odp`), PDF 쪽 넘기기(공유 폴더·클라우드 드라이브 20MB 이하 포함), 사진·동영상·소리 재생, `.zip` 압축 안 파일 아이콘 표를 지원합니다.
  - 미리보기 아래 `[열기]`, `[★ 고정]`, `[경로 복사]` 단추로 바로 이어서 작업할 수 있습니다.
  - *선택 기능 안내*: 한글(`.hwp`, `.hwpx`) 문서를 글자 대신 **원래 서식의 쪽 그림으로 넘겨 보기**를 원하시면 MIT 라이선스의 `rhwp.exe`를 따로 구해 `KanKan.exe`와 같은 폴더에 두면 자동으로 연동됩니다(`rhwp.exe`는 이 저장소와 릴리스에 포함되지 않으며, 없어도 한글 텍스트 검색과 글자 미리보기는 본체만으로 바로 동작합니다).
- **파일 정리 도구 (오른쪽 클릭 → [정리 도구])**
  - **옛 버전 파일 정리**: 비슷한 이름 중 최신만 남기고 이전 파일은 `_이전버전` 폴더로 안전하게 이동(`Ctrl+Z` 되돌리기).
  - **빈 폴더 청소**: 비어 있는 폴더 목록을 먼저 확인한 뒤 휴지통으로 정리(USB·네트워크 폴더 제외).
  - **PDF 합치기 · 쪽 빼기**: 오프라인에서 여러 PDF를 합치거나 원하는 쪽(`2,4-6`)만 뽑아 새 PDF 생성(원본 유지).
  - **사진 용량 줄이기**: 원본을 건드리지 않고 `이름_작게.jpg` 사본 생성.
  - **파일 바구니**, **이름 한꺼번에 바꾸기**(달라진 글자 강조·미리보기·되돌리기·규칙 기억), **두 폴더 비교(`Ctrl+Shift+D`) 및 바뀐 것 복사**, **오늘 바뀐 파일 모아보기**, **같은 확장자 모두 고르기**, **확장자 색 표시**, **깨진 바로 가기 찾기**.
- **압축·공유 폴더·꾸미기**
  - `.zip` 압축·풀기(이름 겹침 시 자동 이름 바꾸기·건너뛰기·덮어쓰기 선택), 네트워크 드라이브·공유 폴더 지원, 원드라이브 온라인 전용 파일 자동 미리보기.
  - 다양한 밝은·어두운 스킨(카드 보기·움직이는 스킨·배경 효과), 파일 종류별 아이콘 모양, 부드러운 휠 스크롤, 끌어 놓기 자석 테두리, 이름 바꾸기 캡슐, 사용자 단축키, 설정 통째로 백업/복원(`KanKanPlus.dll`).
  - `F1` 도움말과 `[도움말] → [바뀐 내용]`에서 판별 변경 사항 확인([CHANGELOG.md](CHANGELOG.md)).

---

## 직접 빌드하기

별도 SDK나 NuGet 패키지 없이 Windows에 기본 내장된 .NET Framework 4 C# 컴파일러(`csc.exe`)로 바로 빌드할 수 있습니다.

1. 저장소를 내려받고 루트 폴더에서 `build.bat`을 실행합니다.
2. `KanKan.exe`와 추가 모듈 `KanKanPlus.dll`이 함께 만들어집니다(`KanKan.exe.config`와 같은 폴더에 두고 실행).
3. 실행 시 설정은 `.exe` 옆 `data` 폴더에 자동 저장됩니다.

### 요구 사항

- Windows 10 / 11 (.NET Framework 4.8 이상, Windows 11에서 제목 줄 스킨 색 연동)
- 오프라인 동작 (네트워크 연결 코드 없음)

---

## 라이선스

[MIT License](LICENSE)

---

## English Summary

**KanKan Explorer** (`v1.10.4`) is a portable, offline multi-pane Windows file explorer written in C# WinForms (.NET Framework 4, zero NuGet dependencies) — built to search even **inside Korean HWP/HWPX documents** alongside Office, PDF, and text files.

- **Quick Start**: Download `kankan-explorer-v1.10.4-win-x64.zip` from [Releases](https://github.com/bbangmioppa/kankan-explorer/releases), extract it to a writable folder, and run `KanKan.exe`.
- **UI Language**: Korean only (English UI was removed in v1.9.7).
- **Highlights**: 1–4 pane dashboard with collapsible sidebar (`Ctrl+B`), tabs, built-in preview (HWP/HWPX text, Excel sheet navigation, PDF pages, media, ZIP table), full-text document search, file cleanup tools (old version archiving, empty folder cleanup, offline PDF merge/extract, image resize, batch rename, folder compare), and customizable skins/icons via `KanKanPlus.dll`.
- **Optional add-on**: Placing MIT-licensed `rhwp.exe` next to `KanKan.exe` enables rendered page-image preview for HWP/HWPX files (not bundled; HWP/HWPX text search and text preview work out of the box without it).
- **Build from source**: Run `build.bat` using the built-in Windows C# compiler (`KanKan.exe` + `KanKanPlus.dll`). MIT licensed.
