// 기능 설명(12/2): 메뉴 툴팁과 F1 '사용법과 단축키' 창이 같은 표(HelpTable)를 쓴다.
// 기능을 새로 만들면 HelpTable 에 Add 한 줄만 더하면 된다. C# 5 문법만 사용.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace KanKan
{
    internal sealed class HelpEntry
    {
        public string Group, Name, What, When;
        private string keys, how;
        // 바꿀 수 있는 단축키는 지금 값을 보여 준다(단축키가 없으면 빈 글).
        public string Keys
        {
            get { Shortcut s = Shortcuts.ForHelp(Name); return s == null ? keys : Shortcuts.KeyText(s.Keys); }
            set { keys = value; }
        }
        public string How
        {
            get
            {
                string today = Shortcuts.Text(Shortcuts.Today);
                return how.Replace("{오늘판키}나 ", today.Length > 0 ? today + "나 " : "");
            }
            set { how = value; }
        }
        public string DGroup { get { return L.T(Group); } }
        public string DName { get { return L.T(Name); } }
        public string DWhat { get { return L.T(What); } }
        public string DWhen { get { return L.T(When); } }
        public string DHow    // 영어 화면용(한국어 화면에서는 How 와 똑같음)
        {
            get
            {
                string today = Shortcuts.Text(Shortcuts.Today);
                string h = L.T(how);
                return L.English ? h.Replace("{오늘판키} or ", today.Length > 0 ? today + " or " : "") : h.Replace("{오늘판키}나 ", today.Length > 0 ? today + "나 " : "");
            }
        }
        public string[] Names;      // 메뉴·버튼에 적힌 이름들(첫 번째가 표에 보이는 이름)
        // 툴팁: 첫 줄 '무엇을 해 줘요', 둘째 줄 '언제 · 단축키'
        public string Tip { get { return L.T(What) + "\n" + L.T(When) + (Keys.Length > 0 ? " · " + Keys : ""); } }
    }

    internal static class HelpTable
    {
        internal static readonly List<HelpEntry> All = new List<HelpEntry>();
        private static string group;

        // 이름("|"로 다른 이름 추가) · 단축키 · 무엇 · 언제 · 어떻게(2~3줄, "\n")
        private static void Add(string names, string keys, string what, string when, string how)
        {
            string[] list = names.Split('|');
            All.Add(new HelpEntry { Group = group, Name = list[0], Names = list, Keys = keys, What = what, When = when, How = how });
        }

        static HelpTable()
        {
            group = "파일";
            Add("새 탭", "Ctrl+T", "지금 폴더를 탭 하나 더 열어요", "보던 화면을 남길 때",
                "고른 칸에 같은 폴더가 새 탭으로 생겨요.\n새 탭에서 다른 폴더로 가도 원래 탭은 그대로예요.");
            Add("탭 닫기", "Ctrl+W", "지금 보는 탭을 닫아요", "다 본 폴더를 치울 때",
                "탭을 가운데(휠) 버튼으로 눌러도 닫혀요.\n고정한 탭과 마지막 남은 탭은 안 닫혀요.");
            Add("닫은 탭 되살리기", "Ctrl+Shift+T", "방금 닫은 탭을 다시 열어요", "실수로 닫았을 때",
                "누를 때마다 최근에 닫은 것부터 하나씩 돌아와요.\n설정에서 이 기능을 끌 수 있어요.");
            Add("폴더 경로 복사", "Ctrl+Shift+C", "지금 폴더 주소를 복사해요", "주소를 붙여 넣을 때",
                "복사한 뒤 메일·메신저·저장 창에 Ctrl+V 하세요.\n탭을 오른쪽 클릭해도 있어요.");
            Add("선택 뒤집기", "Ctrl+Shift+I", "고른 파일은 풀고 안 고른 파일은 골라요", "몇 개만 빼고 다 고를 때",
                "빼고 싶은 파일 몇 개만 먼저 고른 뒤 누르세요.\n파일 줄을 오른쪽 클릭해도 있어요. 빈 폴더에서는 안 돼요.");
            Add("이전 폴더로 돌아가기", "Alt+Backspace", "방금 있던 폴더와 지금 폴더를 오가요", "두 폴더를 번갈아 볼 때",
                "한 번 누르면 방금 있던 폴더로, 또 누르면 다시 지금 폴더로 돌아와요.\n그 폴더가 없어졌으면 아무 일 없이 아래 줄에 알려 줘요. 위 [파일] 메뉴에도 있어요.");
            Add("휴지통 열기", "","버린 파일이 있는 곳을 열어요", "버린 파일을 되살리거나 비울 때",
                "지금 칸에 휴지통이 열려요.\n파일을 오른쪽 클릭해 '복원'을 누르면 원래 자리로 가요.");
            Add("휴지통", "", "파일을 여기로 끌어다 놓으면 휴지통으로 가요", "(되살릴 수 있어요) · 누르면 열려요",
                "윗줄 오른쪽 휴지통이나 오늘 판 '휴지통'에 파일을 끌어 놓아요(한 번 물어봐요).\nUSB·네트워크처럼 휴지통이 없는 곳은 지우지 않고 알려만 줘요.\n누르면 휴지통이 열리고, 오른쪽 클릭 '복원'으로 되살려요.");
            Add("깨진 바로가기 찾기", "", "갈 곳 잃은 바로가기를 찾아요", "바로가기를 눌러도 안 열릴 때",
                "폴더를 고르고 [찾기]를 눌러요. 지우기 전에 먼저 물어봐요.\nUSB·네트워크라 못 보는 것은 '확인 안 됨'이에요.");
            Add("문서 안의 글자로 찾기", "", "문서 속 글자로 파일을 찾아요", "이름은 모르고 내용만 생각날 때",
                "폴더 하나를 골라 글자를 적고 Enter를 눌러요.\n한글·워드·엑셀·PDF·글 파일을 읽어요.\n파일은 안 바꾸고 읽은 글도 저장 안 해요.");
            Add("정리 도구", "", "옛 버전·빈 폴더·PDF·사진 도구가 모여 있어요", "폴더를 정리하거나 보낼 파일을 만들 때",
                "파일 목록에서 오른쪽 클릭 > [정리 도구].\n고른 파일에 쓸 수 없는 항목은 흐리게 보여요.");
            Add("같은 확장자 모두 고르기", "", "고른 파일과 같은 종류를 다 골라요", "PDF만 한꺼번에 옮길 때",
                "파일 하나를 고르고 오른쪽 클릭 > [정리 도구].\n여러 종류를 고르고 누르면 그 종류들이 모두 골라져요. 폴더는 빼요.");
            Add("오늘 바뀐 파일 모아보기", "", "오늘 고친 파일만 한 창에 모아요", "아까 저장한 파일이 어디 있는지 모를 때",
                "지금 폴더와 그 아래 폴더를 훑어 새 창에 보여 줘요.\n[PC 전체]를 누르면 컴퓨터 전체에서 봐요. 위 [파일] 메뉴에도 있어요.");
            Add("PDF 합치기 · 쪽 빼기", "", "PDF를 하나로 합치거나 쪽을 빼요", "서류를 한 파일로 보낼 때",
                "PDF를 Ctrl+클릭으로 고르고 오른쪽 클릭 > [정리 도구].\n순서를 정하고 뺄 쪽은 2,4-6 처럼 적어요. 원본은 그대로예요. 암호 걸린 PDF는 못 해요.");
            Add("사진 용량 줄이기", "", "사진의 작은 사본을 만들어요", "메일·메신저에 여러 장 붙일 때",
                "사진(jpg·png·bmp)을 고르고 오른쪽 클릭 > [정리 도구].\n'이름_작게.jpg'가 새로 생겨요. 원본은 그대로예요.");
            Add("옛 버전 파일 정리", "", "옛 판은 _이전버전으로 옮기고 최신판만 남겨요", "초안·v2·최종이 잔뜩 쌓였을 때",
                "지금 폴더에서 이름이 비슷한 파일을 찾아 목록을 보여 줘요.\n체크한 것만 옮기고 Ctrl+Z 로 되돌려요. 지우지 않아요.");
            Add("빈 폴더 청소", "", "파일 없는 폴더를 휴지통으로 보내요", "정리하고 남은 빈 폴더가 많을 때",
                "지금 폴더 아래를 훑어 목록을 먼저 보여 줘요.\nUSB·네트워크 폴더에서는 안 지워요.");
            Add("확장자 색 표시", "", "PDF·XLS·HWP·ZIP 색 딱지를 켜고 꺼요", "파일 종류를 한눈에 보고 싶을 때",
                "파일 목록 오른쪽 클릭 > [정리 도구] > [확장자 색 표시].\n자세히 보기의 이름 칸이 좁으면 안 보여요.");
            Add("폴더 묶음", "", "같이 여는 폴더들을 묶어 둬요", "일마다 여러 폴더를 열 때",
                "즐겨찾기 메뉴 > 폴더 묶음에서 이름을 붙여 저장하고 한 번에 열어요.\n묶음은 즐겨찾기의 그룹이라 왼쪽 목록에도 보여요.");
            Add("지금 열린 폴더들을 묶음으로 저장", "", "열린 탭들을 이름 붙여 저장해요", "자주 같이 여는 폴더가 열려 있을 때",
                "넣을 폴더를 체크하고 이름을 적으면 돼요.\n같은 이름이 있으면 바꿀지 먼저 물어봐요.");
            Add("이 묶음 모두 열기", "", "묶음 폴더를 한 번에 열어요", "일을 시작할 때",
                "지금 칸에 탭으로 열려요. 이미 열린 폴더는 다시 만들지 않아요.\n못 찾는 폴더는 건너뛰고 아래에 알려 줘요.");
            Add("칸마다 나눠 열기", "", "묶음 폴더를 칸마다 하나씩 열어요", "여러 폴더를 나란히 볼 때",
                "지금 칸부터 차례로 하나씩 열어요.\n폴더가 칸보다 많으면 남는 것은 탭이 돼요.");
            Add("묶음 이름 바꾸기", "", "묶음에 붙인 이름을 바꿔요", "일 이름이 바뀌었을 때",
                "이미 있는 이름을 적으면 두 묶음을 합칠지 물어봐요.");
            Add("묶음 지우기", "", "묶음을 즐겨찾기에서 빼요", "다 끝난 일을 치울 때",
                "먼저 물어봐요. 폴더와 파일은 안 지워져요.");
            Add("즐겨찾기·작업 세트 설정", "", "즐겨찾기·작업 세트를 정리해요", "목록을 손볼 때",
                "설정 창의 즐겨찾기 화면이 열려요.\n여기서 설정 파일이 있는 곳도 찾아갈 수 있어요.");
            Add("PC 전체에서 파일 검색|전체 검색", "Ctrl+Shift+F", "PC 어디든 이름으로 찾아요", "둔 곳을 잊었을 때",
                "이름 일부를 치면 결과가 나와요.\n종류·바뀐 날로 좁히고, [폴더 고르기]로 그 폴더 안에서만 찾을 수 있어요.");
            Add("고정·제외 폴더…|찾기 고정·제외 폴더", "", "찾는 폴더를 고정하고 뺄 폴더를 정해요", "늘 같은 폴더만 찾을 때 · 백업 폴더가 섞일 때",
                "파일 찾기 창의 [고정·제외 폴더…]를 눌러 고르고 [저장]하세요.\n고정 폴더는 창을 열 때마다 그 안에서 찾고(📌 색 글씨), 제외 폴더와 그 아래는 건너뛰어요.\n[취소]는 바꾼 것을 버리고, 저장한 값은 다시 켜도 그대로예요.");
            Add("모든 폴더를 칸칸 탐색기로 열기", "", "다른 앱의 폴더 열기를 받아요", "칸칸을 기본으로 쓸 때",
                "설정 창의 칸 화면에서 켜고 꺼요.\n끄면 예전처럼 Windows 탐색기로 열려요.");
            Add("방금 연 파일 다시 열기", "Ctrl+Shift+R", "칸칸에서 연 파일을 다시 열어요", "닫아 버렸을 때",
                "목록에서 고르면 열려요. 단축키를 누르고 바로 Enter 하면 가장 최근 것이에요.\n이 PC에 10개까지만 남아요(Windows 기본 보기 제외). 설정에서 끄거나 지워요.\n네트워크·USB·클라우드 온라인 전용 파일은 있는 곳만 보여 줘요.");
            Add("→ 옮긴 곳 열기|옮긴 곳 열기", "", "옮긴 파일이 있는 곳을 열어요", "잘 갔는지 볼 때",
                "옮기면 창 아래에 잠깐 버튼이 떠요. 누르면 그 폴더를 열고 옮긴 파일을 골라 둬요.\n마지막에 옮긴 한 곳만, 칸칸을 켠 동안만 기억해요.");
            Add("끝내기", "Alt+F4", "칸칸을 닫아요", "일을 마칠 때",
                "열어 둔 칸과 탭은 저장돼요.\n다음에 켜면 이어서 쓸 수 있어요.");

            group = "보기";
            Add("왼쪽 폴더 나무 보이기|폴더 목록", "F9", "왼쪽 폴더 목록을 켜고 꺼요", "화면을 넓게 쓸 때",
                "F9를 누르면 바로 켜지고 꺼져요.\n보기 메뉴에서 누르면 설정 창이 열려요.");
            Add("폴더 나무 크게·작게", "Ctrl+휠", "왼쪽 폴더 목록 크기를 바꿔요", "글씨가 작게 보일 때",
                "왼쪽 폴더 목록 위에서 Ctrl을 누른 채 휠을 굴려요.\nCtrl+0은 원래 크기예요. 고른 크기는 다시 켜도 남아요.");
            Add("줄 구분 보기|줄 구분", "F8", "파일마다 구분선을 그어 줘요", "긴 목록을 읽을 때",
                "F8로 지금 칸을 바로 바꿔요.\n이 보기에는 이름 찾기 칸과 열 설정이 함께 있어요.");
            Add("파일 미리보기|미리보기", "F7", "고른 파일을 미리 보여 줘요", "열기 전에 확인할 때",
                "F7을 켜고 파일을 고르세요(폴더는 빈 칸). ‘확대 보기’는 휠·끌기,‘원래 보기’는 Windows 문서 화면이에요.\n확대한 글은 ‘끌기’를 눌러 화면 이동과 글 선택을 바꿔요. 고른 글은 Ctrl+C로 복사해요. 큰 창도 같아요.\nWindows 보기는 C:의 지원 문서와 처리기가 필요해요. C:의 8MB 이하 PDF는 그림을 읽으면 쪽을 넘길 수 있어요.");
            Add("모양 설정|스킨", "", "보기·열·색·글꼴을 바꿔요", "화면을 내 눈에 맞출 때",
                "보기 방식, 표시할 열, 스킨(색), 글자 크기를 한곳에서 골라요.\n[스킨 고르기]를 누르면 스킨 40개를 카드마다 작은 미리보기와 설명으로 보고 고를 수 있어요.\n스킨을 바꾸면 물결처럼 부드럽게 번지며 적용돼요('움직임 효과 모두 끄기'로 끌 수 있어요).\n움직이는 스킨 6개(하늘·무지개·오로라·용암·반딧불)는 '움직이는 스킨 끄기'로 정적 색만 볼 수 있어요.\n글자 크기는 칸칸을 다시 켜면 적용돼요.");
            Add("파일 확장자 표시", "", "이름 끝 .xlsx 같은 걸 보여요", "파일 종류를 가릴 때",
                "설정 창에서 켜고 꺼요.\n파일 자체는 바뀌지 않아요.");
            Add("스크롤 막대 보이기", "", "목록 옆 막대를 켜고 꺼요", "끌어서 내리고 싶을 때",
                "설정 창에서 켜고 꺼요.\n막대를 꺼도 마우스 휠로는 내려가요.");
            Add("다른 폴더는 자동으로 새 탭에 열기", "", "폴더를 열 때 새 탭을 만들어요", "원래 폴더를 남길 때",
                "설정 창의 칸 화면에서 켜요.\n한 탭만 그렇게 하려면 탭 고정을 쓰세요.");
            Add("이 폴더에서 이름 찾기", "Ctrl+F", "지금 폴더에서 이름을 걸러요", "파일이 많을 때",
                "목록 위 '이름 찾기' 칸에 일부만 치세요.\nEsc나 '지우기'를 누르면 전부 다시 보여요. (줄 구분 목록에서)");
            Add("목록 새로 고침|새로 고침", "F5", "목록을 다시 읽어요", "바뀐 게 안 보일 때",
                "F5를 누르면 지금 열린 폴더 목록을 다시 읽어요.");
            Add("다음 칸에 열기", "", "지금 폴더를 옆 칸에도 열어요", "두 곳을 나란히 볼 때",
                "칸이 하나뿐이면 두 칸으로 나눠 줘요.\n다음 번호 칸에 같은 폴더가 열려요.");
            Add("두 칸 폴더 맞바꾸기", "", "지금 칸과 다음 칸을 바꿔요", "좌우를 뒤집고 싶을 때",
                "화면에 열린 위치만 서로 바뀌어요.\n파일은 옮기지 않아요.");
            Add("두 폴더 비교 / 해제", "Ctrl+Shift+D", "두 칸의 다른 파일을 표시해요", "복사 확인할 때",
                "두 칸에 폴더를 열고 누르면 '한쪽만'·'다름' 표시가 붙어요. 한 번 더 누르면 해제돼요.\nUSB에 다 복사됐는지, 백업과 원본, 사무실과 집 폴더를 맞춰 볼 때 좋아요.\n표시만 하고 파일은 안 바꿔요. 하위 폴더 안은 안 봐요.");

            Add("오늘 판", "F12", "연 파일·받은 파일을 옆에 모아요", "일을 이어서 할 때",
                "방금 연 파일, 30분 안에 받은 파일, 즐겨찾기, 드라이브 남은 공간이 보여요.\n{오늘판키}나 ✕로 닫아요. 단축키는 설정의 보기·스킨 '단축키 바꾸기'에서 바꿔요.\n효과 끄기도 거기 있어요. 네트워크 드라이브는 재지 않아요.");

            Add("움직임 효과", "", "탭·알림·카드에 은은한 움직임이 있어요", "눈에 거슬릴 때",
                "탭 표시가 고무줄처럼 늘어나고, 이름 바꾸기·복사·옮기기가 끝나면 아래에 ✓ 알림이 떠요.\n즐겨찾기 칸은 올라오고, ‘확인 필요’ 거르기는 부드럽게 나타나요. 일은 늦추지 않아요.\n설정의 모양에서 끌 수 있어요. Windows 애니메이션 효과를 꺼도 저절로 멈춰요.");

            Add("복사 꼬리표·선택 띠", "", "복사·이동하면 꼬리표가 날아가고, 고른 줄에 색 띠가 생겨요", "어디로 갔는지·몇 개 골랐는지 볼 때",
                "복사·이동이 잘 끝나면 '3개 복사' 꼬리표가 도착 폴더로 날아가고 그 폴더가 한 번 반짝여요. 실패·취소에는 안 떠요.\n파일을 고르면 줄 왼쪽에 색 띠가 자라고, 아래 줄에 '3개 골랐어요 · 12 MB'가 보여요.\n설정의 모양에서 각각 끄고, 색·빠르기를 바꿀 수 있어요. Windows 애니메이션을 끄면 저절로 멈춰요.");

            group = "즐겨찾기";
            Add("지금 폴더 추가|즐겨찾기 추가|즐겨찾기에 추가", "Ctrl+D", "이 폴더를 즐겨찾기에 넣어요", "자주 갈 때",
                "이름을 정하면 즐겨찾기 메뉴와 왼쪽 목록에 생겨요.\n메뉴에서 Ctrl+클릭하면 새 탭으로 열려요.");
            Add("즐겨찾기 정리", "", "이름·순서를 바꾸거나 빼요", "목록이 어수선할 때",
                "정리 창에서 고르고 바꾼 뒤 확인하세요.\n즐겨찾기에서 빼도 진짜 폴더는 그대로예요.");

            group = "최근 폴더";
            Add("최근 폴더", "", "방금 다녀온 폴더를 모아요", "다시 돌아갈 때",
                "위 메뉴 '최근 폴더'에서 고르면 지금 칸에 열려요.\nCtrl+클릭하면 새 탭으로 열려요.");

            group = "작업 세트";
            Add("지금 화면을 작업 세트로 저장", "", "칸과 탭과 모양을 저장해요", "같은 일을 자주 할 때",
                "이름을 정하면 작업 세트 메뉴에 생겨요.\n이름을 누르면 그때의 칸 나누기와 탭이 다시 열려요.");
            Add("작업 세트 이름 바꾸기", "", "저장한 묶음 이름을 고쳐요", "헷갈릴 때",
                "바꿀 세트를 고르고 새 이름을 쓰세요.\n담긴 탭은 그대로예요.");
            Add("작업 세트 지우기", "", "안 쓰는 묶음을 목록에서 빼요", "끝난 일을 치울 때",
                "지우기 전에 한 번 물어봐요.\n폴더와 파일은 안 지워져요.");

            Add("작업 세트 불러오기", "", "저장했던 칸과 설정을 다시 열어요", "하던 일을 이어갈 때",
                "윗메뉴 [작업 세트] 아래쪽에서 저장해 둔 이름을 골라요.\n폴더가 없으면 그 탭만 건너뛰어요.");
            Add("작업 세트 내보내기", "", "작업 세트를 옮길 파일로 내놔요", "다른 PC에서 쓸 때",
                "내보낼 세트 이름과 저장할 곳을 골라요. 로컬 탭의 주소가 들어가요.\n공유 서버 탭이나 파일 선택 내용은 파일에 들어가지 않아요.");
            Add("작업 세트 가져오기", "", "파일에 담은 작업 세트를 들여와요", "다른 PC의 세트가 필요할 때",
                ".kankan-layout 파일을 골라 이름을 정해요.\n등록 뒤 [작업 세트] 아래쪽에서 이름을 고르면 적용돼요.");
            Add("직전 작업 세트 불러오기로 되돌리기", "", "세트를 열기 전 모습으로 돌아가요", "다른 세트를 잘못 열었을 때",
                "윗메뉴 [작업 세트]에서 [직전 작업 세트 불러오기로 되돌리기]를 눌러요.\n되돌리기 직전 모습도 자동으로 보관돼요.");

            group = "설정";
            Add("단축키 바꾸기", "", "기능 키를 내 마음대로 바꿔요", "손에 편한 키를 쓸 때",
                "설정의 보기·스킨 → '단축키 바꾸기…' → [바꾸기]를 누르고 새 키를 누르세요.\n겹치는 키와 복사·붙여넣기 같은 필수 키는 막아 줘요.\n[기본 …]이나 '모두 기본값으로'로 되돌려요.");
            Add("설정", "", "칸칸의 동작을 켜고 꺼요", "내 방식에 맞출 때",
                "칸·모양·파일 작업·검색·미리보기·즐겨찾기로 나뉘어 있어요.\n왼쪽 이름을 골라 들어가요.");

            group = "도구";
            Add("다른 앱에서 연 파일 찾기", "", "폴더에서 열려 있는 파일을 찾아요", "옮기기가 안 될 때",
                "살펴볼 폴더를 고르면 다른 프로그램이 쓰는 중인 파일이 나와요.\n결과를 고르면 그 폴더로 갈 수 있어요.");
            Add("인쇄 목록", "", "여러 파일을 한 번에 인쇄해요", "서류를 몰아 뽑을 때",
                "파일을 담고 프린터와 엑셀 시트 범위를 고른 뒤 인쇄하세요.\n끝나면 Windows 기본 프린터는 원래대로 돌아와요.");
            Add("메모장 열기|메모장", "", "Windows 메모장을 띄워요", "잠깐 적어 둘 때",
                "누르면 메모장이 따로 열려요.\n자주 쓰면 설정에서 윗줄 버튼으로 꺼낼 수 있어요.");
            Add("계산기 열기|계산기", "", "Windows 계산기를 띄워요", "숫자를 맞춰 볼 때",
                "누르면 계산기가 따로 열려요.\n자주 쓰면 설정에서 윗줄 버튼으로 꺼낼 수 있어요.");

            Add("글꼴 크게 미리보기", "Ctrl+Shift+G", "글꼴을 큰 글씨로 비교해요", "서류 글꼴을 고를 때",
                "문구를 치고 크기를 끌어 보세요. ☆는 즐겨찾기, 글꼴을 누르면 이름이 복사돼요.\n.ttf·.otf 파일은 더블클릭하면 설치 없이 보여요(설치는 'Windows로 열기').\n글꼴을 설치하거나 지우지 않아요.");

            group = "도움말";
            Add("사용법과 단축키|사용법", "F1", "기능을 찾아 설명을 보여 줘요", "쓰는 법이 궁금할 때",
                "위 검색 칸에 낱말을 치면 바로 걸러져요.\n줄을 고르면 아래 카드에 그림과 쓰는 법이 나와요.");
            Add("첫 사용 안내 다시 보기", "", "켜 두면 편한 설정을 알려 줘요", "처음 쓰는 사람에게",
                "원하는 것만 체크하고 [고른 것 켜기].\n이미 켠 것은 그대로예요.");
            Add("바뀐 내용", "", "판마다 달라진 점을 보여 줘요", "새 판을 받았을 때",
                "맨 위가 가장 새 판이에요.\nF1 도움말 창 아래 단추로도 열려요.");

            group = "윗줄 버튼";
            Add("칸 배치", "", "화면을 1~4칸으로 나눠요", "여러 폴더를 볼 때",
                "그림을 보고 모양을 고르세요. 칸 사이 경계선을 끌면 크기가 바뀌어요.\nCtrl+1~4로 칸을 골라요.");
            Add("보기 방식", "", "목록·아이콘 크기를 바꿔요", "사진을 크게 볼 때",
                "고른 칸에만 적용돼요.\n'Windows 기본 보기'는 Windows 탐색기 모습 그대로 보여 줘요.");
            Add("더보기", "", "윗줄에 없는 버튼이 여기 있어요", "버튼이 안 보일 때",
                "목록에서 고르면 바로 실행돼요.\n자주 쓰는 건 '윗줄에 보일 버튼 고르기'로 꺼내세요.");
            Add("윗줄에 보일 버튼 고르기", "", "자주 쓰는 버튼만 꺼내 둬요", "윗줄을 꾸밀 때",
                "설정 창에서 버튼마다 켜고 꺼요.\n꺼 둔 버튼은 '더보기'에 남아 있어요.");
            Add("바탕화면", "", "지금 칸에서 바탕화면을 열어요", "바로 가고 싶을 때",
                "고른 칸의 위치가 바탕화면으로 바뀌어요.");
            Add("다운로드", "", "지금 칸에서 다운로드를 열어요", "받은 파일을 찾을 때",
                "고른 칸의 위치가 다운로드 폴더로 바뀌어요.");
            Add("내 PC", "", "드라이브 목록을 열어요", "USB를 찾을 때",
                "고른 칸에 C:·D:·USB·공유 드라이브가 남은 용량 막대와 함께 보여요.\n막대가 빨강이면 90% 넘게 찬 거예요. 더블클릭하면 열려요.");

            group = "파일 오른쪽 클릭";
            Add("열기", "", "고른 파일이나 폴더를 열어요", "더블클릭 대신",
                "파일은 연결된 프로그램으로, 폴더는 지금 칸에서 열려요.");
            Add("폴더를 새 탭으로 열기", "Ctrl+Enter", "폴더를 새 탭에서 열어요", "둘 다 둘 때",
                "폴더 하나를 골랐을 때 눌러요.");
            Add("되돌리기", "Ctrl+Z", "방금 한 파일 작업을 취소해요", "실수했을 때",
                "메뉴에 무엇을 되돌리는지 적혀 있어요.\nCtrl+Z는 도착 칸에 그 작업의 되돌리기 안내가 보일 때 쓸 수 있어요.");
            Add("잘라내기", "Ctrl+X", "옮길 파일을 집어 둬요", "다른 곳으로 옮길 때",
                "흐리게 보이면 집은 상태예요.\n갈 폴더에서 Ctrl+V 하면 옮겨져요.");
            Add("복사", "Ctrl+C", "파일을 복사해 둬요", "한 벌 더 둘 때",
                "갈 폴더에서 Ctrl+V 하면 사본이 생겨요.");
            Add("붙여넣기", "Ctrl+V", "집어 둔 파일을 여기에 놓아요", "복사·잘라낸 뒤",
                "Ctrl+C나 Ctrl+X로 집은 파일이 지금 폴더에 들어가요.\n복사하지 못한 것이 있으면 아래 알림줄에 이유를 한 줄로 알려 줘요.\n(경로가 너무 길어요 · 다른 프로그램이 쓰고 있어요 · 빈 공간이 모자라요 · 그 밖의 오류)");
            Add("다른 칸으로 복사", "F5", "옆 칸 폴더에 사본을 만들어요", "두 칸을 열었을 때",
                "F5는 목록에서 파일을 고르고, F5·F6 설정이 켜져 있고\n칸이 둘 이상, 다음 칸에 폴더가 열렸을 때만 복사할지 물어봐요.\n조건이 안 맞으면 F5는 새로 고침이에요.");
            Add("다른 칸으로 이동", "F6", "옆 칸 폴더로 옮겨요", "파일을 정리할 때",
                "F6은 목록에서 파일을 고르고, F5·F6 설정이 켜져 있고\n칸이 둘 이상, 다음 칸에 폴더가 열렸을 때만 옮길지 물어봐요.\n조건이 안 맞으면 F6은 아무것도 안 해요.");
            Add("이름 바꾸기", "F2", "파일 이름을 고쳐요", "이름을 잘못 지었을 때",
                "'확장자 빼고 이름만 선택' 설정이 켜져 있으면 확장자 앞까지만 골라져요(끄면 전체).\n이름 열이 맨 앞이 아니면 새 이름을 쓰는 작은 창이 떠요.\nEnter로 확정, Esc로 취소해요.");
            Add("휴지통으로 보내기", "Delete", "파일을 휴지통에 넣어요", "필요 없을 때",
                "로컬 디스크는 휴지통으로 보내기 전에 물어봐요.\n공유 폴더에서 Delete 또는 Shift+Delete를 누르면 휴지통 없이 영구 삭제될 수 있다고 물어봐요.\n오른쪽 클릭으로 지울 때는 Windows가 안내를 맡아요.");
            Add("이 파일을 사용 중인 프로그램", "", "파일을 붙잡은 앱을 알려 줘요", "안 지워질 때",
                "파일 하나를 고르고 누르세요.\n나온 프로그램을 닫은 뒤 다시 해 보세요.");
            Add("다른 프로그램으로 열기", "", "열 프로그램을 골라 열어요", "다른 앱으로 볼 때",
                "파일 하나를 고르면 Windows의 프로그램 고르기 창이 떠요.");
            Add("경로·이름 복사", "", "전체 주소나 이름만 복사해요", "서류에 적을 때",
                "전체 경로, 파일 이름만, 폴더 경로 중에서 골라요.\n여러 개를 골라도 돼요.");
            Add("새로 만들기", "", "새 폴더·빈 문서를 만들어요", "새 일을 시작할 때",
                "폴더·바로 가기·텍스트·한글·엑셀처럼 이 PC에 등록된 형식 중에서 골라요.\n지금 폴더에 생기고 바로 이름을 바꿀 수 있어요.");
            Add("이미지 빠른 편집 · 다른 파일로 저장", "", "사진을 돌리고 줄여 저장해요", "첨부하기 전에",
                "회전, 크기 바꾸기, PNG·JPG 변환을 골라요.\n원본은 두고 다른 파일로 저장해요.");
            Add("메모 쓰기|메모 고치기|폴더 메모 쓰기|폴더 메모 고치기|이 폴더 메모 쓰기|이 폴더 메모 고치기", "", "파일·폴더에 한 줄 메모를 붙여요", "까먹기 쉬울 때",
                "마우스를 올리면 메모가 보이고, 폴더 메모는 위쪽에 한 줄로 나와요.\n빈 곳에서 누르면 지금 폴더 메모예요.");
            Add("메모 지우기|폴더 메모 지우기", "", "붙여 둔 메모를 없애요", "일이 끝났을 때",
                "메모만 지워져요. 파일은 그대로예요.");
            Add("인쇄 목록에 담기", "", "고른 파일을 인쇄 대기에 넣어요", "나중에 몰아 뽑을 때",
                "담으면 인쇄 목록 창이 열려요.\n거기서 순서를 정하고 한 번에 인쇄해요.");
            Add("압축 파일 내용 보기 · 골라서 풀기", "", "압축 속 파일만 골라 풀어요", "일부만 필요할 때",
                "zip 파일 하나를 고르고 누르세요.\n필요한 것만 골라 풀 곳을 정해요.");
            Add("파일 바구니에 담기", "", "여러 폴더의 파일을 한 목록에 모아요", "여러 파일을 한꺼번에 첨부할 때",
                "오른쪽 클릭으로 담거나 바구니에 끌어 놓으세요. 바구니에서 첨부할 앱으로 끌거나 [모두 복사]를 눌러 붙여넣으세요.");
            Add("파일 바구니 열기…", "", "지금 모아 둔 파일을 보여 줘요", "담아 둔 파일을 첨부할 때",
                "빈 곳을 오른쪽 클릭해도 열 수 있어요. 파일 원본은 제자리에 있어요.");
            Add("압축하기", "", "고른 것을 zip 파일로 묶어요", "메일로 보낼 때",
                "파일·폴더를 고르고 누르면 지금 폴더에 zip이 생겨요. 같은 이름이 있으면 (2)를 붙여요.\n큰 것은 진행 창이 뜨고 취소할 수 있어요. 원본은 그대로예요.");
            Add("압축 풀기", "", "zip을 새 폴더에 다 풀어요", "받은 압축을 열 때",
                "압축 이름의 새 폴더가 생겨요(있으면 (2)). 있던 파일은 안 덮어써요.\nzip만 돼요. 7z·rar·암호 압축은 압축 프로그램으로 푸세요.");
            Add("바로 가기 만들기", "", "여는 지름길 파일을 만들어요", "원본은 두고 쉽게 열 때",
                "지금 폴더에 '이름 - 바로 가기'가 생겨요. 바탕화면으로 옮겨 써도 돼요.");
            Add("터미널에서 열기", "", "이 폴더에서 명령 창을 열어요", "명령어를 칠 때",
                "폴더 하나를 골랐으면 그 폴더, 아니면 지금 폴더에서 PowerShell이 열려요.");
            Add("Windows 메뉴 더 보기", "", "Windows가 주는 메뉴를 띄워요", "찾는 항목이 없을 때",
                "보내기, 다른 압축 프로그램, 백신 검사 같은 항목이 여기 있어요.\n여기서 한 일은 칸칸 '되돌리기'에 안 남을 수 있어요.");
            Add("속성", "Alt+Enter", "Windows 속성 창을 열어요", "크기·만든 날·위치를 볼 때",
                "파일·폴더를 오른쪽 클릭하고 '속성'을 누르세요(안 고르면 지금 폴더).\n여러 개를 고르면 한 창에 합쳐 보여요. 왼쪽 폴더 나무에서도 돼요.");
            Add("여기에 붙여넣기", "", "복사한 파일을 이 폴더에 넣어요", "폴더 나무에서 바로 넣을 때",
                "왼쪽 폴더 나무에서 폴더를 오른쪽 클릭하면 보여요.\n잘라내기 한 것은 옮겨지고, 복사한 것은 복사돼요.");
            Add("새 폴더 만들기", "", "이 폴더 안에 새 폴더를 만들어요", "정리할 칸이 필요할 때",
                "왼쪽 폴더 나무에서 폴더를 오른쪽 클릭하면 보여요.\n같은 이름이 있으면 뒤에 (2)처럼 번호를 붙여요.");
            Add("다른 칸에서 열기", "", "고른 폴더를 다른 칸에 열어요", "두 칸을 나란히 볼 때",
                "칸이 둘 이상일 때 보여요. 몇 번 칸에 열지 골라요.");
            Add("즐겨찾기에서 빼기", "", "즐겨찾기 목록에서 지워요", "더 안 쓸 때",
                "폴더 자체는 그대로 있어요. 목록에서만 빠져요.");
            Add("폴더 크기 보기", "", "폴더가 차지한 크기를 재요", "공간이 부족할 때",
                "폴더 하나를 고르고 누르세요(안 고르면 지금 폴더).\n계산하는 동안 화면은 안 멈추고, 취소할 수 있어요.");
            Add("사진 찍은 날짜로 정리", "", "사진을 날짜별로 모아 줘요", "사진이 뒤섞였을 때",
                "미리 보기 표를 확인하고 [실행]을 누르세요.\n지우지 않고, [되돌리기]로 원래대로 돌릴 수 있어요.");
            Add("이름 한꺼번에 바꾸기", "F2 (여러 개)", "여러 파일 이름을 규칙으로 한 번에 바꿔요", "사업명·날짜·번호를 맞출 때",
                "두 개 이상 고르고 F2 또는 오른쪽 클릭 → [이름 한꺼번에 바꾸기…]를 눌러요.\n글자 바꾸기·사업명/오늘·수정 날짜/순번 넣기·자주 쓰는 프리셋 저장을 지원해요. 미리보기 표를 확인한 뒤 [바꾸기]를 누르고, [되돌리기]로 한 번에 원래대로 돌려요.");

            group = "탭·칸";
            Add("같은 칸에 복제", "", "이 탭을 똑같이 하나 더 열어요", "갈라져 볼 때",
                "탭을 더블클릭해도 돼요.\n탭 색도 같이 따라가요.");
            Add("탭 고정|탭 고정 해제", "", "이 폴더 탭을 붙박아 둬요", "늘 쓰는 폴더일 때",
                "고정한 탭에서 다른 폴더를 열면 새 탭에 열려요.\n고정한 탭은 실수로 닫히지 않아요.");
            Add("다른 탭 닫기", "", "이 탭만 남기고 닫아요", "탭이 너무 많을 때",
                "고정한 탭은 남아요.");
            Add("고정 탭 빼고 전부 닫기", "", "고정한 탭만 남기고 닫아요", "탭이 쌓였을 때",
                "탭이나 칸 번호를 오른쪽 클릭해요.\n고정한 탭이 없으면 지금 보는 탭 하나는 남겨요. 닫은 탭은 Ctrl+Shift+T로 되살려요.");
            Add("탭 여러 개 고르기", "", "고른 탭을 한 번에 옮겨요", "탭 여러 개를 옮길 때",
                "Shift+클릭은 지금 탭부터 누른 탭까지, Ctrl+클릭은 하나씩 더하거나 빼요.\n고른 탭을 끌어 놓거나 오른쪽 클릭 → '선택한 탭 옮기기'. 그냥 누르면 풀려요.");
            Add("탭 색", "", "탭에 색을 칠해 구분해요", "탭이 헷갈릴 때",
                "탭을 오른쪽 클릭해 색을 고르세요.");
            Add("칸 이름 바꾸기", "", "칸 번호 대신 이름을 붙여요", "칸 쓰임이 정해졌을 때",
                "칸 번호를 오른쪽 클릭해요.\n비워 두면 다시 번호가 보여요.");

            group = "키보드·마우스";
            Add("폴더 열기·주소 입력", "Ctrl+L", "주소를 직접 써서 가요", "주소를 알 때",
                "쓸 칸을 클릭하면 번호와 테두리에 색이 들어와요. 폴더는 더블클릭으로 열어요.\nCtrl+L(F4·Alt+D)은 주소 쓰기, Alt+←→(마우스 옆 버튼)는 뒤로·앞으로, Alt+↑·Backspace는 위 폴더예요.");
            Add("칸·탭 옮겨 다니기", "Ctrl+Tab", "다음 탭이나 칸으로 가요", "손을 안 뗄 때",
                "Ctrl+Tab·Ctrl+Shift+Tab은 탭 넘기기, Ctrl+1~4는 칸 고르기예요.\n탭 이름을 끌면 순서를 바꾸거나 다른 칸으로 옮길 수 있어요.");
            Add("끌어다 놓기", "", "끌어서 복사하거나 옮겨요", "눈으로 옮길 때",
                "다른 칸으로 끌면 같은 드라이브는 옮기기, 다른 드라이브는 복사예요.\nCtrl을 누르면 복사, Shift를 누르면 옮기기예요.");
            Add("열 설정·정렬", "", "보고 싶은 열과 순서를 골라요", "크기·날짜로 볼 때",
                "칸 위 정렬 단추(예: 이름 ▲)나 열 제목을 눌러 순서를 바꿔요.\n'이 칸만'과 '모든 칸 똑같이'를 고를 수 있어요.\n보일 열은 '열 설정'에서 골라요.");

            group = "알아서 해 주는 것";
            Add("USB·네트워크 무응답 안내", "", "답 없는 드라이브를 알려 줘요", "화면이 안 열릴 때",
                "3초 넘게 답이 없으면 그 칸에 안내가 떠요. '다시 시도'나 '닫기'를 누르세요.\n늦게라도 답이 오면 저절로 열리고, 다른 칸은 계속 쓸 수 있어요.");
            Add("공유 드라이브도 칸칸 화면", "", "Z:·서버 폴더도 똑같이 보여요", "공유 폴더를 열 때",
                "1.5초 안에 답이 오면 칸칸 화면, 늦으면 Windows 기본 화면으로 열려요.\n\\\\서버\\공유 주소가 Z: 같은 드라이브와 같으면 그 문자로 열어요.");
            Add("다른 드라이브 미리보기", "", "느린 USB에서도 안 멈춰요", "USB 파일을 볼 때",
                "C: 밖 드라이브는 3초 넘게 걸리면 알아서 손을 떼요.\n못 읽은 파일은 다시 고르면 다시 시도해요.");
            Add("브라우저의 '폴더에서 보기'", "", "받은 파일을 칸칸에서 보여 줘요", "다운로드 직후",
                "엣지·크롬에서 폴더 보기를 누르면 칸칸 탭에 그 파일이 골라진 채 열려요.\n설정의 칸 화면에서 끌 수 있어요.");
            Add("방금 내려받은 파일 색", "", "받은 지 30분 안 파일을 칠해요", "방금 받은 걸 찾을 때",
                "초록 줄에 마우스를 올리면 풀리는 시각이 보여요. 설정의 파일 작업에서 꺼요.\n복사·옮기기·압축 풀기·이름 바꾼 파일, USB·네트워크는 안 칠해요.\n"
                + "큰 파일은 받기 시작한 때부터 세요.");
            Add("어디서 받았지? (받은 곳)", "", "받은 사이트를 아래 줄에 보여 줘요", "모르는 파일일 때",
                "파일 하나를 고르면 창 아래 오른쪽에 '○○에서 받음'이 나와요. 다시 받으러 갈 때도 좋아요.\n주소의 긴 꼬리표는 빼고 사이트 이름만 보여 줘요. 아무 데도 보내거나 적어 두지 않아요.\n표시가 없거나 USB·네트워크면 '확인 안 됨'이에요.");
            Add("되돌리기 알림줄", "", "옮기기·지우기 뒤 5초간 떠요", "바로 취소할 때",
                "창 아래 [되돌리기]를 누르면 방금 한 일이 취소돼요.\n도착 칸에 Ctrl+Z 안내가 보일 때는 그 칸에서 단축키를 쓸 수 있어요.");
            Add("자주 가는 폴더 추천", "", "많이 연 폴더를 위에 보여요", "즐겨찾기를 안 했을 때",
                "세 번 이상 연 폴더가 왼쪽 목록에 나타나요.\n설정에서 끌 수 있어요.");
        }

        // 메뉴 글 → 이름표: 단축키 표시(&F)·괄호 설명·… ·상태 꼬리를 뗀다.
        internal static string Clean(string text)
        {
            string s = Regex.Replace(text ?? "", @"\(&.\)", "").Replace("…", "").Trim();
            s = Regex.Replace(s, @"\s*· (켜짐|꺼짐|일부만 연결됨|On|Off|Partially connected|Partly connected|Partially enabled|Partly enabled|Enabled|Disabled)…?$", "");
            s = Regex.Replace(s, @"\s*\([^()]*\)\s*$", "");
            s = s.Trim();
            if (s.StartsWith("칸 배치:") || s.StartsWith("Pane layout:")) return "칸 배치";
            if (s.StartsWith("보기:") || s.StartsWith("View:")) return "보기 방식";
            if (s.StartsWith("되돌리기:") || s.StartsWith("Undo:")) return "되돌리기";
            if (s.StartsWith("바뀐 내용 ·") || s.StartsWith("What's changed ·")) return "바뀐 내용";
            return s;
        }

        internal static HelpEntry Find(string text)
        {
            string name = Clean(text);
            HelpEntry found = All.FirstOrDefault(e => e.Names.Contains(name));
            if (found == null && L.English)
            {
                string ko = L.Ko(name); found = All.FirstOrDefault(e => e.Names.Contains(ko));
                if (found == null) { ko = Clean(L.Ko(text)); found = All.FirstOrDefault(e => e.Names.Contains(ko)); }
            }   // 영어 글자는 한국어 이름표로 되돌려 찾음
            return found;
        }

        internal static string TipOf(string text) { HelpEntry e = Find(text); return e == null ? null : e.Tip; }

        internal static void Tip(ToolStripItem item)
        {
            string tip = TipOf(item.Text);
            if (tip == null) return;
            item.ToolTipText = tip;
            var parent = item as ToolStripMenuItem;
            if (parent == null) return;
            SubTips(parent, tip);
            parent.DropDownOpening += delegate { SubTips(parent, TipOf(parent.Text) ?? tip); };     // 열 때 새로 채우는 목록(받을 칸 등)
        }

        // 단축키를 바꾼 뒤 이미 달아 둔 설명을 새로 적는다(사건 처리기는 늘리지 않음).
        internal static void Retip(ToolStripItem item)
        {
            string tip = TipOf(item.Text);
            if (tip == null) return;
            item.ToolTipText = tip;
            var parent = item as ToolStripMenuItem;
            if (parent != null) SubTips(parent, tip);
        }

        // 하위 메뉴 줄은 윗줄의 설명을 그대로 쓴다(칸 이름 같은 사용자 글로 표를 찾지 않음).
        internal static void SubTips(ToolStripMenuItem parent, string tip)
        {
            if (!parent.HasDropDownItems) return;
            foreach (ToolStripItem sub in parent.DropDownItems)
            {
                if (sub is ToolStripSeparator) continue;
                sub.ToolTipText = tip;
                var deeper = sub as ToolStripMenuItem;
                if (deeper != null) SubTips(deeper, tip);
            }
        }

        // 고정 항목 묶음에만 쓴다(즐겨찾기 이름 같은 사용자 글에는 쓰지 않음).
        internal static void Tips(ToolStripItemCollection items)
        {
            foreach (ToolStripItem item in items) if (!(item is ToolStripSeparator)) Tip(item);
        }

        // 검색: 띄어쓰기로 나눈 낱말이 모두 들어 있는 줄(대소문자·낱말 안 띄어쓰기 무시)
        internal static bool Matches(HelpEntry e, string query)
        {
            string hay = Squash(e.Group + String.Join("", e.Names) + e.Keys + e.What + e.When + e.How);
            if (L.English) hay += Squash(e.DGroup + e.DName + e.DWhat + e.DWhen + e.DHow);
            return (query ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).All(w => hay.Contains(Squash(w)));
        }

        private static string Squash(string s) { return s.Replace(" ", "").Replace("\n", "").ToLowerInvariant(); }
    }

    // F1: 검색할 수 있는 기능 목록과 선택한 기능의 그림 설명 카드.
    internal sealed class HelpDialog : Form
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string subApp, string subIdList);

        internal readonly TextBox Search = new TextBox { BorderStyle = BorderStyle.FixedSingle, AccessibleName = L.T("기능 찾기") };
        internal readonly DataGridView Grid = new DataGridView();
        internal readonly HelpDetail Detail = new HelpDetail { Dock = DockStyle.Bottom, UseMnemonic = false };
        internal readonly Label Empty = new Label { Text = L.T("찾는 기능이 없어요 · 다른 말로 찾아보세요"), TextAlign = ContentAlignment.MiddleCenter, Visible = false };
        private readonly Font bold;
        private readonly Label count = new Label();
        private readonly Panel card = new Panel { Dock = DockStyle.Bottom };
        private readonly VScrollBar cardScroll = new VScrollBar { TabStop = true, AccessibleName = L.T("기능 설명 스크롤") };
        internal bool Quiet;    // 점검용: 초점 안 뺏고 띄우기
        protected override bool ShowWithoutActivation { get { return Quiet || base.ShowWithoutActivation; } }

        internal HelpDialog(Font font, Rectangle screen)
        {
            Text = L.T("칸칸 탐색기 사용법");
            Font = font;
            bold = new Font(font, FontStyle.Bold);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = false; ShowIcon = false;
            ClientSize = new Size(Math.Min((int)(860 * ExplorerTheme.Zoom), screen.Width - 55), Math.Min((int)(690 * ExplorerTheme.Zoom), screen.Height - 85));
            Padding = new Padding(14, 10, 14, 10);

            var top = new Panel { Dock = DockStyle.Top, Height = font.Height * 2 + 28, Padding = new Padding(12, 6, 12, 8) };
            var title = new Label { Text = L.T("기능 설명"), Dock = DockStyle.Fill, Font = bold, TextAlign = ContentAlignment.MiddleLeft };
            count.Dock = DockStyle.Right; count.Width = font.Height * 6; count.TextAlign = ContentAlignment.MiddleRight;
            Search.Dock = DockStyle.Bottom;
            top.Controls.Add(title); top.Controls.Add(count); top.Controls.Add(Search);

            Grid.Dock = DockStyle.Fill;
            Grid.ReadOnly = true; Grid.RowHeadersVisible = false; Grid.MultiSelect = false;
            Grid.AllowUserToAddRows = false; Grid.AllowUserToDeleteRows = false; Grid.AllowUserToResizeRows = false;
            Grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            Grid.BorderStyle = BorderStyle.None; Grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            Grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            Grid.EnableHeadersVisualStyles = false; Grid.StandardTab = true;
            Grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            Grid.RowTemplate.Height = font.Height + 10;
            Grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            Grid.ColumnHeadersHeight = font.Height + 12;
            string[] heads = { L.T("기능"), L.T("언제 쓰나"), L.T("단축키") };
            float[] weights = { 46, 34, 20 };
            for (int i = 0; i < heads.Length; i++)
                Grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = heads[i], FillWeight = weights[i], SortMode = DataGridViewColumnSortMode.NotSortable });

            Grid.Controls.Add(Empty);
            Grid.Resize += delegate { PlaceEmpty(); };
            Detail.Bold = bold;
            Detail.Dock = DockStyle.None;
            Detail.Padding = new Padding(14, 12, 14, 12);
            card.Padding = new Padding(1);
            card.Controls.Add(Detail);
            card.Controls.Add(cardScroll);
            cardScroll.ValueChanged += delegate { Detail.Top = card.Padding.Top - cardScroll.Value; };
            card.MouseWheel += ScrollCard;
            Detail.MouseWheel += ScrollCard;
            Resize += delegate { FitCard(); };
            var close = new RoundedButton { Text = L.T("닫기"), Dock = DockStyle.Bottom, Height = 36, DialogResult = DialogResult.OK, Kind = Kind.Normal };
            CancelButton = close;
            close.Click += delegate { Close(); };

            var changes = new RoundedButton { Text = L.F("바뀐 내용 · {0}", AppVersion.Label), Dock = DockStyle.Bottom, Height = 36, Kind = Kind.Normal };
            changes.Click += delegate { using (var dialog = new ChangesDialog(Font, screen)) dialog.ShowDialog(this); };
            Controls.Add(Grid);
            Controls.Add(top);
            Controls.Add(card);
            Controls.Add(changes);
            Controls.Add(close);
            MainForm.ApplySkinTo(this);
            ApplyColors();
            top.BackColor = ExplorerTheme.Toolbar;
            title.BackColor = count.BackColor = top.BackColor;
            count.ForeColor = ExplorerTheme.SubInk(top.BackColor);

            Grid.CurrentCellChanged += delegate { ShowDetail(); };
            Search.TextChanged += delegate { Fill(); };
            Search.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Down) { Grid.Focus(); e.SuppressKeyPress = true; } };
            Fill();
            Shown += delegate
            {
                if (ExplorerTheme.IsDark && !SystemInformation.HighContrast)
                    foreach (ScrollBar bar in Grid.Controls.OfType<ScrollBar>()) try { SetWindowTheme(bar.Handle, "DarkMode_Explorer", null); } catch { }
                if (!Quiet) Search.Focus();
                Fill();
            };
        }

        private void ApplyColors()
        {
            Grid.BackgroundColor = ExplorerTheme.Surface;
            Grid.GridColor = ExplorerTheme.Divider;
            Grid.DefaultCellStyle.BackColor = ExplorerTheme.Surface;
            Grid.DefaultCellStyle.ForeColor = ExplorerTheme.Text;
            Grid.DefaultCellStyle.SelectionBackColor = ExplorerTheme.Hover;
            Grid.DefaultCellStyle.SelectionForeColor = ExplorerTheme.Text;
            Grid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
            Grid.ColumnHeadersDefaultCellStyle.BackColor = ExplorerTheme.Toolbar;
            Grid.ColumnHeadersDefaultCellStyle.ForeColor = ExplorerTheme.Text;
            Grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = ExplorerTheme.Toolbar;
            Grid.Columns[2].DefaultCellStyle.ForeColor = ExplorerTheme.MutedText;         // 단축키 열만 회색
            Grid.Columns[2].DefaultCellStyle.SelectionForeColor = ExplorerTheme.SubInk(ExplorerTheme.Hover);
            card.BackColor = ExplorerTheme.Divider;
            Detail.BackColor = ExplorerTheme.Surface;
            Detail.ForeColor = ExplorerTheme.Text;
            Empty.BackColor = ExplorerTheme.Surface;
            Empty.ForeColor = ExplorerTheme.MutedText;
        }

        private void PlaceEmpty() { Empty.SetBounds(0, Grid.ColumnHeadersHeight + 8, Grid.ClientSize.Width, Font.Height * 3); }

        private void Fill()
        {
            Grid.Rows.Clear();
            string last = null;
            int first = -1, named = -1, matches = 0;
            foreach (HelpEntry e in HelpTable.All.Where(x => HelpTable.Matches(x, Search.Text)))
            {
                if (e.Group != last)
                {
                    last = e.Group;
                    DataGridViewRow head = Grid.Rows[Grid.Rows.Add(e.DGroup, "", "")];
                    head.DefaultCellStyle.BackColor = head.DefaultCellStyle.SelectionBackColor = ExplorerTheme.Toolbar;
                    head.DefaultCellStyle.Font = bold;
                }
                int i = Grid.Rows.Add("   " + e.DName, e.DWhen, e.Keys);
                Grid.Rows[i].Tag = e;
                matches++;
                if (first < 0) first = i;
                if (named < 0 && Search.Text.Trim().Length > 0 && (e.Name.IndexOf(Search.Text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0 || e.DName.IndexOf(Search.Text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)) named = i;
            }
            count.Text = L.F("기능 {0}개", matches);
            if (first >= 0) { Grid.FirstDisplayedScrollingRowIndex = 0; Grid.CurrentCell = Grid.Rows[named >= 0 ? named : first].Cells[0]; }   // 맨 위부터 보여 주되, 이름이 맞는 줄이 아래면 그 줄이 보이게 따라간다
            ShowDetail();
        }

        private void ShowDetail()
        {
            var e = Grid.CurrentRow == null ? null : Grid.CurrentRow.Tag as HelpEntry;
            Empty.Visible = Grid.Rows.Count == 0;
            PlaceEmpty();
            if (e == null && !Empty.Visible) return;
            Detail.Entry = e;
            Detail.Text = e == null ? "" : HelpDetail.Describe(e);
            Detail.AccessibleName = e == null ? L.T("기능 설명") : Detail.Text;
            card.Visible = e != null;
            FitCard();
            cardScroll.Value = 0;
            Detail.Invalidate();
        }

        private void FitCard()
        {
            if (Detail.Entry == null) return;
            int width = Math.Max(1, ClientSize.Width - Padding.Horizontal - card.Padding.Horizontal);
            int needed = Detail.Needed(Detail.Text, width - Detail.Padding.Horizontal) + Detail.Padding.Vertical;
            int limit = Math.Max(Font.Height * 5, ClientSize.Height - Font.Height * 8 - 90);
            card.Height = Math.Min(needed + card.Padding.Vertical, limit);
            int viewport = card.Height - card.Padding.Vertical;
            bool scrolling = needed > viewport;
            int barWidth = scrolling ? SystemInformation.VerticalScrollBarWidth : 0;
            int bodyWidth = Math.Max(1, width - barWidth);
            int bodyHeight = Detail.Needed(Detail.Text, Math.Max(1, bodyWidth - Detail.Padding.Horizontal)) + Detail.Padding.Vertical;
            cardScroll.SetBounds(card.Padding.Left + bodyWidth, card.Padding.Top, barWidth, viewport);
            cardScroll.LargeChange = Math.Max(1, viewport);
            cardScroll.SmallChange = Font.Height;
            cardScroll.Maximum = Math.Max(0, bodyHeight - 1);
            cardScroll.Visible = scrolling;
            cardScroll.Value = Math.Min(cardScroll.Value, Math.Max(0, bodyHeight - viewport));
            Detail.SetBounds(card.Padding.Left, card.Padding.Top - cardScroll.Value, bodyWidth, bodyHeight);
            cardScroll.BringToFront();
        }

        private void ScrollCard(object sender, MouseEventArgs e)
        {
            if (!cardScroll.Visible) return;
            int target = cardScroll.Value - Math.Sign(e.Delta) * Font.Height * 3;
            cardScroll.Value = Math.Min(Math.Max(0, target), cardScroll.Maximum - cardScroll.LargeChange + 1);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && Search.TextLength > 0)
            {
                Search.Clear();
                Search.Focus();
                return true;
            }
            if ((Search.Focused || Grid.ContainsFocus) && (keyData == Keys.Up || keyData == Keys.Down))
            {
                int next = Grid.CurrentRow == null ? -1 : Grid.CurrentRow.Index;
                int step = keyData == Keys.Down ? 1 : -1;
                for (next += step; next >= 0 && next < Grid.Rows.Count; next += step)
                {
                    if (Grid.Rows[next].Tag == null) continue;
                    Grid.CurrentCell = Grid.Rows[next].Cells[0];
                    break;
                }
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) bold.Dispose();
            base.Dispose(disposing);
        }
    }

    // 그림은 기능을 실행하는 위치를 가리켜요. 실제 화면의 버튼은 작동시키지 않아요.
    internal sealed class HelpDetail : Label
    {
        internal Font Bold;
        internal HelpEntry Entry;
        private const TextFormatFlags Flags = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl;

        internal static string Describe(HelpEntry e)
        {
            string path = WhereToClick(e);
            return e.DName + "\n" + e.DWhat + "\n\n" + L.T("언제 써요") + "  ·  " + e.DWhen
                + "\n\n" + L.T("어떻게 써요") + "\n" + (path.Length > 0 ? path + "\n" : "") + e.DHow
                + (e.Keys.Length > 0 ? "\n\n" + L.T("단축키") + "  ·  " + e.Keys : "");
        }

        private static string WhereToClick(HelpEntry e)
        {
            switch (e.Group)
            {
                case "작업 세트":
                    if (e.Name == "작업 세트 불러오기" || e.Name == "직전 작업 세트 불러오기로 되돌리기") return "";
                    return L.F("윗메뉴 [작업 세트] → {0}", e.DName);
                case "최근 폴더": return L.T("윗메뉴 [최근 폴더]에서 돌아갈 폴더를 골라요.");
                case "설정": return e.Name == "설정" ? L.T("윗메뉴 [설정]을 눌러요.") : L.T("설정 → 보기·스킨 → 단축키 바꾸기");
                case "윗줄 버튼":
                    if (e.Name == "윗줄에 보일 버튼 고르기") return L.F("윗줄 [더보기] → {0}", e.DName);
                    return L.F("윗줄에서 [{0}]을 찾아요. 안 보이면 [더보기]를 열어요.", e.DName);
                case "파일 오른쪽 클릭":
                    if (e.Names.Contains("이 폴더 메모 쓰기"))
                        return L.T("파일을 오른쪽 클릭 → 메모 쓰기 · 폴더를 고르면 폴더 메모 쓰기 · 빈 곳에서는 이 폴더 메모 쓰기");
                    if (e.Name == "메모 지우기")
                        return L.T("메모가 있는 파일·폴더를 오른쪽 클릭 → 메모 지우기 또는 폴더 메모 지우기");
                    string selection = e.Name == "붙여넣기" || e.Name == "새로 만들기" ? "목록 빈 곳" : "파일·폴더";
                    return L.F("{0}을 오른쪽 클릭 → {1}", L.T(selection), e.DName);
                case "탭·칸":
                    return L.F("{0}를 오른쪽 클릭 → {1}", L.T(e.Name == "칸 이름 바꾸기" ? "칸 번호" : "탭 이름"), e.DName);
                case "키보드·마우스":
                case "알아서 해 주는 것": return "";
                default: return L.F("윗메뉴 [{0}] → {1}", e.DGroup, e.DName);
            }
        }

        private int PictureWidth(int width) { return width >= Font.Height * 28 ? Font.Height * 10 : 0; }
        private int TextWidth(int width) { return Math.Max(1, width - PictureWidth(width) - (PictureWidth(width) > 0 ? 14 : 0)); }

        internal int Needed(string text, int width)
        {
            int cut = text.IndexOf('\n');
            if (cut < 0) return Font.Height;
            int bodyWidth = TextWidth(width);
            int height = Measure(text.Substring(0, cut), Bold, bodyWidth) + 5 + Measure(text.Substring(cut + 1), Font, bodyWidth);
            return PictureWidth(width) == 0 ? height + Font.Height * 6 + 8 : Math.Max(height, Font.Height * 6);
        }

        private static int Measure(string text, Font font, int width)
        {
            return TextRenderer.MeasureText(text, font, new Size(width, 10000), Flags).Height;
        }

        protected override void OnPaint(PaintEventArgs e) { SafePaint.Run(this, e.Graphics, delegate { PaintBody(e); }); }

        private void PaintBody(PaintEventArgs e)
        {
            if (Entry == null) return;
            var area = new Rectangle(Padding.Left, Padding.Top, ClientSize.Width - Padding.Horizontal, ClientSize.Height - Padding.Vertical);
            int picture = PictureWidth(area.Width);
            int pictureHeight = Font.Height * 6;
            int cut = Text.IndexOf('\n');
            var diagram = picture > 0
                ? new Rectangle(area.Right - picture, area.Top, picture, pictureHeight)
                : new Rectangle(area.Left, area.Top + Measure(Text.Substring(0, cut), Bold, area.Width) + 5 + Measure(Text.Substring(cut + 1), Font, area.Width) + 8, area.Width, pictureHeight);
            DrawLocation(e.Graphics, diagram);
            area.Width = TextWidth(area.Width);
            if (picture == 0) area.Height -= pictureHeight + 8;
            string head = Text.Substring(0, cut);
            int used = Measure(head, Bold, area.Width) + 5;
            TextRenderer.DrawText(e.Graphics, head, Bold, area, ExplorerTheme.AccentText, Flags);
            var body = new Rectangle(area.X, area.Y + used, area.Width, Math.Max(1, area.Height - used));
            TextRenderer.DrawText(e.Graphics, Text.Substring(cut + 1), Font, body, ForeColor, Flags);
        }

        private void DrawLocation(Graphics g, Rectangle bounds)
        {
            int line = Font.Height;
            string group = Entry.Group;
            string location = L.T(group);
            int target = 0;
            switch (group)
            {
                case "윗줄 버튼": target = 1; break;
                case "탭·칸": target = 2; break;
                case "파일 오른쪽 클릭": target = 3; break;
                case "키보드·마우스": target = Entry.Keys.Length > 0 ? 4 : 3; break;
                case "알아서 해 주는 것": target = 3; location = L.T("자동으로 표시"); break;
            }
            if (target == 4) location = L.T("키보드");
            const TextFormatFlags single = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
            using (var panel = new SolidBrush(ExplorerTheme.Toolbar))
            using (var highlight = new SolidBrush(ExplorerTheme.Hover))
            using (var frame = new Pen(ExplorerTheme.Divider))
            using (var ink = new Pen(ExplorerTheme.AccentText, 2))
            {
                g.FillRectangle(panel, bounds);
                g.DrawRectangle(frame, bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
                int x = bounds.X + 8, y = bounds.Y + 4, w = bounds.Width - 16;
                var map = new Rectangle(x, y, w, line * 3);
                g.DrawRectangle(frame, map);
                for (int row = 0; row < 3; row++)
                {
                    int top = y + row * line;
                    if (row > 0) g.DrawLine(frame, x, top, x + w, top);
                    int markerWidth = row == 0 ? w / 4 : w / 2;
                    int markerX = x + 4 + (row == 1 ? w / 5 : 0);
                    if (target == row)
                    {
                        var marker = new Rectangle(markerX, top + 2, markerWidth, line - 4);
                        g.FillRectangle(highlight, marker);
                        g.DrawRectangle(ink, marker);
                        TextRenderer.DrawText(g, target == 0 ? location : target == 1 ? L.T("버튼") : L.T("탭"), Font, marker, ExplorerTheme.Text, single | TextFormatFlags.HorizontalCenter);
                    }
                    else g.DrawLine(frame, markerX, top + line / 2, markerX + markerWidth, top + line / 2);
                }
                if (target >= 3)
                {
                    var marker = new Rectangle(x + w / 3, y + line + 2, w * 2 / 3 - 3, line * 2 - 5);
                    g.FillRectangle(panel, marker);
                    g.DrawRectangle(ink, marker);
                    TextRenderer.DrawText(g, target == 4 ? Entry.Keys : group == "알아서 해 주는 것" ? L.T("안내") : group == "파일 오른쪽 클릭" ? L.T("우클릭") : L.T("파일 목록"),
                        Font, marker, ExplorerTheme.Text, single | TextFormatFlags.HorizontalCenter);
                }
                TextRenderer.DrawText(g, location, Bold, new Rectangle(x, y + line * 3 + 2, w, line), ExplorerTheme.Text, single);
                TextRenderer.DrawText(g, Entry.DName, Font, new Rectangle(x, y + line * 4 + 3, w, line), ExplorerTheme.AccentText, single);
            }
        }
    }

    internal sealed class CompareHelpCard : Panel, IMessageFilter
    {
        [DllImport("user32.dll")] private static extern bool IsChild(IntPtr parent, IntPtr child);
        private readonly Control opener;
        private readonly Form owner;
        private readonly Font normal, bold, small;

        internal CompareHelpCard(Form form, Control anchor, Control under)
        {
            owner = form; opener = anchor;
            normal = ExplorerTheme.UiFont(9.5f); bold = ExplorerTheme.UiFont(9.5f, FontStyle.Bold); small = ExplorerTheme.UiFont(8.5f);
            BackColor = ExplorerTheme.Field;
            DoubleBuffered = true;
            int line = normal.Height + 6;
            int badge = TextRenderer.MeasureText(L.T("한쪽만"), normal).Width + 4;
            int wide = new[] { L.T("다른 쪽에는 없어요"), L.T("크기나 고친 시각이 달라요") }.Max(t => TextRenderer.MeasureText(t, normal).Width) + badge + 8;
            wide = Math.Max(wide, Uses.Concat(new[] { L.T("표시만 하고 파일은 안 바꿔요") }).Max(t => TextRenderer.MeasureText(t, normal).Width));
            wide = Math.Max(wide, TextRenderer.MeasureText(DownloadLine, normal).Width + badge + 8);
            // 좁은 창에서는 카드도 창 안에 맞춘다(긴 글은 줄임표).
            Size = new Size(Math.Max(1, Math.Min(wide + 36, form.ClientSize.Width - 12)), Math.Max(1, Math.Min(line * (RecentDownload.Enabled ? 9 : 8) + 22, form.ClientSize.Height - 8)));
            form.Controls.Add(this);
            Point at = form.PointToClient(anchor.PointToScreen(Point.Empty));
            int y = form.PointToClient(under.PointToScreen(new Point(0, under.Height))).Y + 2;
            Location = new Point(Math.Max(4, Math.Min(at.X - 24, form.ClientSize.Width - Width - 8)), Math.Max(4, Math.Min(y, form.ClientSize.Height - Height - 4)));
            BringToFront();
            Application.AddMessageFilter(this);
            owner.Deactivate += Away;
        }

        private static readonly string DownloadLine = L.T("30분 안에 내려받은 파일");
        internal static readonly string[] Uses = { L.T("· USB에 다 복사됐는지 확인"), L.T("· 백업 폴더 ↔ 원본 폴더"), L.T("· 사무실 폴더 ↔ 집 폴더") };

        protected override void OnPaint(PaintEventArgs e) { SafePaint.Run(this, e.Graphics, delegate { PaintBody(e); }); }

        private void PaintBody(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            int line = normal.Height + 6, y = 9;
            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            using (var edge = new Pen(FolderCompare.CardEdge)) g.DrawRectangle(edge, 0, 0, Width - 1, Height - 1);
            Action<string, Font, Color, int> write = (text, font, color, x) =>
                TextRenderer.DrawText(g, text, font, new Rectangle(x, y, Width - x - 8, line), color, flags);
            write(L.T("색 표시의 뜻"), bold, ExplorerTheme.Text, 12); y += line;
            int badgeWidth = TextRenderer.MeasureText(L.T("한쪽만"), normal).Width + 4;
            foreach (int mark in new[] { FolderCompare.OnlyHere, FolderCompare.Different })
            {
                var badge = new Rectangle(12, y + 2, badgeWidth, line - 4);     // 목록의 배지와 같은 모양
                FolderCompare.DrawBadge(g, badge, mark);
                TextRenderer.DrawText(g, FolderCompare.WordOf(mark), normal, badge, FolderCompare.InkOf(mark), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                write(mark == FolderCompare.OnlyHere ? L.T("다른 쪽에는 없어요") : L.T("크기나 고친 시각이 달라요"), normal, ExplorerTheme.Text, 20 + badgeWidth);
                y += line;
            }
            if (RecentDownload.Enabled)
            {   // 목록의 초록 줄과 같은 모양(바탕 + 왼쪽 띠)
                var sample = new Rectangle(12, y + 2, badgeWidth, line - 4);
                using (var fill = new SolidBrush(RecentDownload.RowTint(ExplorerTheme.Field, ExplorerTheme.IsDark))) g.FillRectangle(fill, sample);
                using (var stripe = new SolidBrush(RecentDownload.Stripe(ExplorerTheme.IsDark))) g.FillRectangle(stripe, sample.Left, sample.Top, 3, sample.Height);
                write(DownloadLine, normal, ExplorerTheme.Text, 20 + badgeWidth);
                y += line;
            }
            write(L.T("표시만 하고 파일은 안 바꿔요"), small, ExplorerTheme.MutedText, 12); y += line + 4;
            write(L.T("이럴 때 써요"), bold, ExplorerTheme.Text, 12); y += line;
            foreach (string use in Uses) { write(use, normal, ExplorerTheme.Text, 12); y += line; }
        }

        public bool PreFilterMessage(ref Message m)
        {
            // 이름·주소를 편집하는 중의 Esc는 카드를 닫고 편집기에도 그대로 보낸다.
            if (m.Msg == 0x100 && (Keys)(int)m.WParam == Keys.Escape) { bool editing = Native.IsEdit(m.HWnd); Dispose(); return !editing; }
            // 왼쪽·오른쪽·휠·뒤로/앞으로(X) 버튼: 창 안(0x20_)과 테두리·제목줄(NC 0xA_)
            bool down = m.Msg == 0x201 || m.Msg == 0x204 || m.Msg == 0x207 || m.Msg == 0x20B || m.Msg == 0xA1 || m.Msg == 0xA4 || m.Msg == 0xA7 || m.Msg == 0xAB;
            if (down && m.HWnd != Handle && !IsChild(Handle, m.HWnd) && !(opener.IsHandleCreated && m.HWnd == opener.Handle)) Dispose();
            return false;   // 누른 것은 그대로 전달
        }

        private void Away(object sender, EventArgs e) { Dispose(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { Application.RemoveMessageFilter(this); owner.Deactivate -= Away; if (Parent != null) Parent.Controls.Remove(this); }
            base.Dispose(disposing);
        }
    }

#if KANKAN_TESTS
    // 도움말 점검(평소엔 안 씀): KANKAN_TEST_HELP="빈폴더"(그 안에 시험 exe를 둠) → help_test.txt 와 캡처. 진짜 입력·초점은 안 씀.
    internal static class HelpSelfTest
    {
        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern IntPtr GetFocus();
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

        // 하위 메뉴를 끝까지 따라가며 설명이 윗줄과 같은지 본다(열 때 채우는 목록은 열기 알림을 직접 불러 채움).
        private static void SubCheck(ToolStripItem item, string path, List<string> bad, List<string> seen)
        {
            var parent = item as ToolStripMenuItem;
            if (parent == null || !parent.HasDropDownItems) return;
            typeof(ToolStripDropDownItem).GetMethod("OnDropDownShow", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(parent, new object[] { EventArgs.Empty });
            foreach (ToolStripItem sub in parent.DropDownItems)
            {
                if (sub is ToolStripSeparator) continue;
                seen.Add(sub.Text);
                if (String.IsNullOrEmpty(sub.ToolTipText) || sub.ToolTipText != parent.ToolTipText) bad.Add(path + ">" + sub.Text);
                SubCheck(sub, path + ">" + sub.Text, bad, seen);
            }
        }

        private static IEnumerable<Control> Tree(Control c) { return c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(Tree(x))); }

        private static void Pump(int ms)
        {
            var t = Stopwatch.StartNew();
            while (t.ElapsedMilliseconds < ms) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
        }

        private static void Shot(Form form, string file)
        {
            using (var bmp = new Bitmap(form.Width, form.Height))
            {
                using (Graphics g = Graphics.FromImage(bmp)) { IntPtr dc = g.GetHdc(); PrintWindow(form.Handle, dc, 2); g.ReleaseHdc(dc); }
                bmp.Save(file);
            }
        }

        private static void Click(Control c)
        {
            PostMessage(c.Handle, 0x201, (IntPtr)1, (IntPtr)0x00030003);
            PostMessage(c.Handle, 0x202, IntPtr.Zero, (IntPtr)0x00030003);
            Pump(300);
        }

        internal static void Run(string work)
        {
            var log = new StringBuilder();
            int fails = 0;
            string outFile = Path.Combine(work, "help_test.txt");
            Action<string, bool, string> check = delegate(string title, bool ok, string detail)
            {
                if (!ok) fails++;
                log.AppendLine((ok ? "[통과] " : "[실패] ") + title + (detail.Length > 0 ? " · " + detail : ""));
                File.WriteAllText(outFile, log.ToString(), Encoding.UTF8);
            };
            if (!AppDomain.CurrentDomain.BaseDirectory.StartsWith(Path.GetFullPath(work), StringComparison.OrdinalIgnoreCase))
            { check("시험 exe는 점검 폴더 안에 두어야 함", false, ""); return; }

            var all = HelpTable.All;
            var longLines = all.SelectMany(e => e.Tip.Split('\n').Where(l => l.Length > 30).Select(l => e.Name + "(" + l.Length + ") " + l)).ToArray();
            check("툴팁은 2줄 · 한 줄 30자 이하(" + all.Count + "개)", all.All(e => e.Tip.Split('\n').Length == 2) && longLines.Length == 0,
                "가장 긴 줄 " + all.SelectMany(e => e.Tip.Split('\n')).Max(l => l.Length) + "자 " + String.Join(" / ", longLines));
            check("툴팁 첫 줄이 메뉴 이름 되풀이가 아님 · 해요체", all.All(e => !e.Names.Contains(e.What) && e.What.EndsWith("요")), String.Join(",", all.Where(e => !e.What.EndsWith("요")).Select(e => e.Name).ToArray()));
            var many = all.Where(e => e.How.Split('\n').Length > 3).Select(e => e.Name).ToArray();
            check("'어떻게'는 3줄 이하", many.Length == 0, String.Join(",", many));
            var dup = all.SelectMany(e => e.Names).GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
            check("이름 겹침 없음", dup.Length == 0, String.Join(",", dup));

            Func<string, string> how = n => HelpTable.Find(n).How;
            check("F5·F6 설명에 조건", new[] { "새로 고침", "다른 칸으로 복사", "다른 칸으로 이동" }.All(n => how(n).Contains("파일을") && how(n).Contains("설정") && how(n).Contains("칸이 둘 이상") && how(n).Contains("폴더가 열")) && how("다른 칸으로 이동").Contains("아무것도 안 해요"), "");
            check("F2 설명에 조건", how("이름 바꾸기").Contains("설정") && how("이름 바꾸기").Contains("맨 앞이 아니면"), "");
            check("설정 메뉴 이름", HelpTable.Find("즐겨찾기·작업 세트 설정…") != null && HelpTable.Find("설정 폴더 열기") == null, "");

            string a = Path.Combine(work, "a"), b = Path.Combine(work, "b");
            Directory.CreateDirectory(a); Directory.CreateDirectory(b);
            File.WriteAllText(Path.Combine(a, "보고서.txt"), "1"); File.WriteAllText(Path.Combine(b, "보고서.txt"), "12345");
            File.WriteAllText(Path.Combine(a, "도면.txt"), "x"); File.WriteAllText(Path.Combine(b, "사진목록.txt"), "y");
            Directory.CreateDirectory(Store.Dir);
            File.WriteAllText(Path.Combine(Store.Dir, "새소식.json"), "[]", Encoding.UTF8);    // 캡처에 새소식 카드가 안 겹치게
            File.WriteAllLines(Path.Combine(Store.Dir, "session.txt"), new[] { "layout=2", "welcome=0", "preview=0", "dashboard=0",
                "browserFolderCatch=0", "pane0=0\t" + a, "pane1=0\t" + b }, Encoding.UTF8);
            IntPtr front = GetForegroundWindow();
            using (var form = new MainForm())
            {
                form.TestQuiet = true; form.ShowInTaskbar = false;
                form.StartPosition = FormStartPosition.Manual; form.Bounds = new Rectangle(-32000, -32000, 1280, 720);
                form.Show(); Pump(2500);
                form.SetActive(form.TestPane(0), false);
                form.TestPane(0).ChangeLook(FolderLook.Grid); form.TestPane(1).ChangeLook(FolderLook.Grid); Pump(2000);

                var missing = new List<string>();
                var subBad = new List<string>();
                var subSeen = new List<string>();
                int tipped = 0;
                var fileMenu = form.TestPane(0).Current.TestFileMenu;
                typeof(ToolStripDropDown).GetMethod("OnOpening", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(fileMenu, new object[] { new System.ComponentModel.CancelEventArgs() });
                foreach (var set in form.TestMenuSets())
                    foreach (ToolStripItem item in set.Value)
                    {
                        if (item is ToolStripSeparator || item is ToolStripStatusLabel) continue;
                        if (HelpTable.Find(item.Text) == null) missing.Add(set.Key + ">" + item.Text);
                        else if (set.Key != "위 메뉴" && item.ToolTipText != HelpTable.TipOf(item.Text)) missing.Add(set.Key + ">" + item.Text + "(툴팁 없음)");
                        else tipped++;
                        if (set.Key != "위 메뉴") SubCheck(item, set.Key + ">" + item.Text, subBad, subSeen);
                    }
                check("설명 표에 빠진 메뉴·버튼 없음", missing.Count == 0, "확인 " + tipped + "개 " + String.Join(" / ", missing.ToArray()));
                check("하위 메뉴에도 설명", subBad.Count == 0 && new[] { "전체 경로", "오늘 날짜 폴더", "PNG로 변환" }.All(subSeen.Contains), "확인 " + subSeen.Count + "개 " + String.Join(" / ", subBad.ToArray()));

                foreach (int preset in new[] { 0, 3 })
                {
                    string tone = preset == 0 ? "light" : "dark", word = preset == 0 ? "밝은" : "어두운";
                    form.TestSkinScript("1:" + preset); Pump(1500);
                    form.ToggleCompare(); Pump(2500);
                    CompareBar bar = form.TestCompareBar;
                    Control focusControl = form.ActiveControl; IntPtr focus = GetFocus();
                    Click(bar.HelpButton);
                    check(word + " · '?' 누르면 카드 열림", bar.Card != null && bar.Card.Visible && bar.Card.Top >= bar.Bottom, bar.Message);
                    check(word + " · 카드가 초점을 안 뺏음", form.ActiveControl == focusControl && GetFocus() == focus && bar.Card != null && !bar.Card.ContainsFocus, "");
                    check(word + " · '?'는 회색 글 바로 뒤", bar.HelpButton.Left == bar.TailRight, "글 끝=" + bar.TailRight + " ?=" + bar.HelpButton.Left);
                    Shot(form, Path.Combine(work, tone + "_card.png"));
                    if (bar.Card != null) Click(bar.Card);
                    check(word + " · 카드 안을 눌러도 안 닫힘", bar.Card != null, "");
                    Click(form.TestPane(1));
                    check(word + " · 바깥 누르면 닫힘", bar.Card == null, "");
                    Click(bar.HelpButton); Click(bar.HelpButton);
                    check(word + " · '?' 다시 누르면 닫힘", bar.Card == null, "");
                    Click(bar.HelpButton);
                    PostMessage(form.TestPane(1).Handle, 0x20B, (IntPtr)0x00010020, (IntPtr)0x00030003); Pump(300);
                    check(word + " · 바깥 '뒤로' 버튼으로 닫힘", bar.Card == null, "");
                    foreach (int nc in new[] { 0xA1, 0xA4, 0xA7, 0xAB })
                    {
                        Click(bar.HelpButton);
                        Message press = Message.Create(form.Handle, nc, IntPtr.Zero, IntPtr.Zero);
                        bool eaten = bar.Card == null || bar.Card.PreFilterMessage(ref press);
                        check(word + " · 테두리·제목줄 누름(0x" + nc.ToString("X") + ") → 닫고 그대로 전달", !eaten && bar.Card == null, "");
                    }
                    Click(bar.HelpButton);
                    Message esc = Message.Create(form.Handle, 0x100, (IntPtr)(int)Keys.Escape, IntPtr.Zero);
                    check(word + " · 편집 중 아니면 Esc는 카드만", bar.Card != null && bar.Card.PreFilterMessage(ref esc) && bar.Card == null, "");
                    ListView list = Tree(form.TestPane(0).Current).OfType<ListView>().First(l => l.Visible && l.Items.Count > 0);
                    list.Items[0].Selected = true; list.LabelEdit = true; list.Items[0].BeginEdit(); Pump(300);
                    IntPtr edit = SendMessage(list.Handle, 0x1018, IntPtr.Zero, IntPtr.Zero);
                    Click(bar.HelpButton);
                    bool both = bar.Card != null && edit != IntPtr.Zero && SendMessage(list.Handle, 0x1018, IntPtr.Zero, IntPtr.Zero) == edit;
                    if (both) { PostMessage(edit, 0x100, (IntPtr)(int)Keys.Escape, (IntPtr)0x00010001); Pump(500); }
                    check(word + " · 이름 편집 중 Esc → 카드 닫고 편집기도 받음", both && bar.Card == null && SendMessage(list.Handle, 0x1018, IntPtr.Zero, IntPtr.Zero) == IntPtr.Zero && File.Exists(Path.Combine(a, "도면.txt")), "편집+카드=" + both);
                    Click(bar.HelpButton);
                    if (bar.Card != null) { PostMessage(bar.Handle, 0x100, (IntPtr)(int)Keys.Escape, IntPtr.Zero); Pump(300); }
                    check(word + " · Esc로 닫힘", bar.Card == null, "");
                    Click(bar.HelpButton);
                    form.ToggleCompare(); Pump(1000);
                    check(word + " · 비교 해제하면 카드도 닫힘", bar.Card == null && !form.Controls.OfType<CompareHelpCard>().Any(), "");

                    using (var help = new HelpDialog(form.Font, new Rectangle(0, 0, 1920, 1080)))
                    {
                        help.Quiet = true; help.StartPosition = FormStartPosition.Manual; help.Location = new Point(-32000, -32000);
                        help.Show(); Pump(800);
                        Func<string[]> names = () => help.Grid.Rows.Cast<DataGridViewRow>().Where(r => r.Tag != null).Select(r => ((HelpEntry)r.Tag).Name).ToArray();
                        check(word + " · F1 처음엔 전부", names().Length == all.Count, names().Length + "/" + all.Count);
                        Shot(help, Path.Combine(work, tone + "_help.png"));
                        var cutOff = new List<string>();
                        foreach (DataGridViewRow row in help.Grid.Rows)
                        {
                            HelpEntry entry = row.Tag as HelpEntry;
                            if (entry == null) continue;
                            help.Grid.CurrentCell = row.Cells[0];
                            int inner = help.Detail.Width - help.Detail.Padding.Horizontal;
                            if (help.Detail.Entry != entry || help.Detail.Needed(help.Detail.Text, inner) > help.Detail.Height - help.Detail.Padding.Vertical)
                                cutOff.Add(entry.Name);
                        }
                        check(word + " · 골라 보면 카드가 바뀌고 모든 설명이 카드 안", cutOff.Count == 0 && !help.Empty.Visible, String.Join(",", cutOff));
                        help.Search.Text = "usb"; Pump(300);
                        check(word + " · 검색 'usb'(대소문자 무시)", names().Contains("USB·네트워크 무응답 안내") && names().Contains("두 폴더 비교 / 해제") && names().Length < 12, String.Join(",", names()));
                        help.Search.Text = "ctrl+shift+d"; Pump(300);
                        check(word + " · 단축키로 검색", names().Length == 1 && names()[0] == "두 폴더 비교 / 해제" && help.Detail.Text.Contains("한쪽만"), String.Join(",", names()));
                        help.Search.Text = "사진 날짜"; Pump(300);
                        check(word + " · 낱말 두 개", names().Contains("사진 찍은 날짜로 정리"), String.Join(",", names()));
                        help.Search.Text = "두 폴더"; Pump(300);
                        check(word + " · 검색하면 이름이 맞는 줄을 먼저 고름", help.Detail.Text.StartsWith("두 폴더 비교"), help.Detail.Text);
                        Shot(help, Path.Combine(work, tone + "_help_search.png"));
                        help.Search.Text = "없는낱말zzz"; Pump(300);
                        check(word + " · 없는 낱말 → 표에 회색 안내", help.Grid.Rows.Count == 0 && help.Empty.Visible && help.Empty.Text == "찾는 기능이 없어요 · 다른 말로 찾아보세요" && help.Empty.ForeColor == ExplorerTheme.MutedText && help.Empty.Width > 100, help.Empty.Bounds.ToString());
                        Shot(help, Path.Combine(work, tone + "_help_empty.png"));
                        help.Search.Text = ""; Pump(300);
                        check(word + " · 지우면 다시 전부", names().Length == all.Count, "");
                        help.Close();
                    }
                }
                foreach (int narrow in new[] { 620, 420, 300 })
                {
                    form.MinimumSize = Size.Empty;
                    form.Bounds = new Rectangle(-32000, -32000, narrow, 360); Pump(800);
                    if (!form.TestCompareBar.Active) { form.ToggleCompare(); Pump(2000); }
                    CompareBar nb = form.TestCompareBar;
                    Click(nb.HelpButton);
                    Rectangle card = nb.Card == null ? Rectangle.Empty : nb.Card.Bounds;
                    check("좁은 창 " + narrow + " · '?'가 '비교 해제'와 안 겹침 · 카드가 창 안", nb.HelpButton.Right <= nb.CloseButton.Left && nb.HelpButton.Left >= 0 && !card.IsEmpty && form.ClientRectangle.Contains(card), "폭=" + form.ClientSize.Width + " ?=" + nb.HelpButton.Bounds + " 해제=" + nb.CloseButton.Left + " 카드=" + card);
                    Shot(form, Path.Combine(work, "narrow_" + narrow + ".png"));
                    form.ToggleCompare(); Pump(800);
                }
                check("시험 중 앞 창 안 바뀜", GetForegroundWindow() == front || !form.ContainsFocus, "");
                form.Close();
            }
            log.AppendLine("설명 넣은 기능 " + all.Count + "개 · " + (fails == 0 ? "모두 통과" : "실패 " + fails + "건"));
            File.WriteAllText(outFile, log.ToString(), Encoding.UTF8);
        }
    }
#endif
}
