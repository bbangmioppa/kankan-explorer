# KanKan Explorer

A multi-pane file explorer for Windows, written in C# WinForms. It builds with the compiler that already ships with Windows: no SDK, no NuGet packages, no installer, no administrator rights.

**The user interface is currently Korean only.** Translation help is very welcome.

## Screenshots

All pictures use made-up folders and files.

![Four panes](docs/screenshots/panes.png)

![Folder compare](docs/screenshots/compare.png)

![Batch rename with preview](docs/screenshots/rename.png)

## Features

- 1 to 4 panes, each with tabs; reopen a closed tab
- Favorites, folder bundles and saved work sets
- Whole-PC file name search, and text search inside documents
- File preview pane
- Compare two folders side by side
- Batch rename with a preview and one-step undo
- Find broken shortcuts
- Recycle-bin button you can drag files onto
- Side panel with recently opened and recently downloaded files
- Skins, rebindable keyboard shortcuts, searchable help on F1

The program contains no code that connects to the network.

## Requirements

- Windows with .NET Framework 4.x (developed on Windows 11; other versions are not verified)

## Build and run

```bat
git clone https://github.com/bbangmioppa/kankan-explorer.git
cd kankan-explorer
build.bat
KanKan.exe
```

Settings are saved in a `data\` folder next to the executable.

To uninstall: if you turned on "open all folders with KanKan" in the app, turn it off first, then close the app and delete the folder.

## Usage examples

1. **Move downloads where they belong.** Open two panes, check the side panel for recent downloads, and press F6 to move the selected files to the other pane.
2. **Check that a copy to USB is complete.** Open the source folder and the USB folder in two panes and press Ctrl+Shift+D. Files that exist on one side only, or differ, are marked.
3. **Rename a batch of files.** Select the files, choose batch rename, check the preview table, run it, and undo in one step if the result is wrong.

| Key | Action |
|---|---|
| Ctrl+T / Ctrl+W | New tab / close tab |
| Ctrl+Shift+F | Search the whole PC by file name |
| Ctrl+Shift+D | Compare two folders |
| F5 / F6 | Copy / move to the other pane |
| F7 / F12 | Preview pane / recent-files panel |
| F1 | Help |

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) and [GOOD_FIRST_ISSUES.md](GOOD_FIRST_ISSUES.md).

## License

MIT. See [LICENSE](LICENSE).

---

## 한국어 요약

창을 1~4칸으로 나눠 쓰는 Windows 파일 탐색기예요. Windows에 기본으로 들어 있는 컴파일러로 `build.bat` 한 번이면 만들어지고, 설치와 관리자 권한이 필요 없어요. 인터넷에 연결하는 코드는 없어요.

- 칸마다 탭, 즐겨찾기·작업 세트, PC 전체 이름 검색, 문서 안 글자 찾기, 미리보기
- 두 폴더 비교, 이름 한꺼번에 바꾸기(되돌리기), 깨진 바로가기 찾기, 최근 연 파일·받은 파일 모음
- 설정은 실행 파일 옆 `data\` 폴더에 저장돼요.
