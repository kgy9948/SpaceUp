# Changelog

## 1.9.1 (2026-12-25) — 창 크기와 업데이트 고침 · Window size and update fixes
- 창을 최대화 · 최소화에서 되돌릴 때마다 길어져 목록 아래쪽이 화면 밖으로 나가던 문제를 고쳤습니다
- 앱 안에서 업데이트하면 지금 쓰는 SpaceUp 이 그 자리에서 바뀝니다. 모든 사용자용으로 폴더를 직접 골라 설치했을 때 사용자 폴더에 하나 더 깔리고 쓰던 것은 옛 버전으로 남던 문제를 고쳤습니다

---
- Coming back from maximised or minimised no longer makes the window taller, which pushed the end of the list off the screen
- Updating from inside the app now replaces the SpaceUp you use. If it was installed for all users in a folder of your choice, a second copy went into your user folder and the one in use stayed old

## 1.9.0 (2026-12-25) — 되돌림 상자 · 지난주와 비교 · 닮은 사진 고르기 · Undo box, last week compared, similar photos
- **되돌림 상자**: 지운 파일을 같은 드라이브의 상자에 14일(3~90일) 동안 맡아 둡니다. 원래 자리 · 시간 · 속성 그대로 되돌리고, 다른 곳에 꺼낼 수도 있습니다. 상자에 있는 동안은 빈 공간이 늘지 않으며, 얼마를 언제까지 맡고 있는지 늘 보여 줍니다. 기한이 지나도 묻지 않고 지우지 않습니다
- **지우기 전 미리 열기**: 지울 파일 안을 그 자리에서 넘겨 보고, 남길 것은 빼 둡니다. 지울 때마다 되돌림 상자 · 휴지통 · 바로 삭제 가운데 고릅니다
- **지난주와 비교**: 폴더 크기 › 늘어난 곳. 늘어난 만큼을 가장 깊은 폴더에 한 번씩만 짚고, 새로 생긴 것과 옮긴 것을 나눠 보여 줍니다. 원하면 SpaceUp 을 연 날마다 뒤에서 한 번 기록합니다
- **폴더 지킴이**: 폴더에 한도와 까닭을 적어 두면, SpaceUp 을 열 때 재서 넘었는지 알려 줍니다. 알리기만 하고 지우지 않습니다
- **닮은 사진 고르기** (중복 파일): 같은 사진의 다른 크기와 연달아 찍은 사진을 나란히 놓고, 차이가 분명할 때만 한 장을 까닭과 함께 추천합니다. 고르는 것은 직접 합니다. 눈을 감았는지는 알아보지 못합니다
- 🧪 실험실: **언제 꽉 차나** · **빈 공간 지도 시간 여행**
- 더 안전하게: 검사한 뒤에 바뀐 파일과 남길 파일이 없어진 묶음은 건드리지 않습니다. 폴더 밖으로 나가는 링크는 따라가지 않고, 클라우드에만 있는 파일은 검사에서 뺍니다. 휴지통에 들어가지 않을 만큼 큰 파일은 Windows 가 먼저 묻습니다
- 명령 줄: `undo` · `grow` · `guard` · `junk --box` · `empty --box`, `similar` 는 실험실을 켜지 않아도 됩니다

---
- **Undo box**: removed files stay in a box on the same drive for 14 days (3 to 90). They go back to the same place with the same dates and attributes, or you can take them out elsewhere. Free space does not grow while they are in the box, and SpaceUp always shows how much it holds and until when. Nothing is deleted after that without asking
- **Look inside before deleting**: page through the files you are about to delete and set aside the ones to keep. Choose undo box, recycle bin or permanent deletion each time
- **Compared with last week**: Folder sizes › What grew. Every grown byte is shown once, at the deepest folder, and new or moved folders are marked. SpaceUp can record quietly once on days you open it
- **Folder keeper**: give a folder a limit and a reason, and SpaceUp measures it when you open the app and tells you if it is over. It only tells, it never deletes
- **Pick similar photos** (Duplicates): different sizes of one photo and burst shots side by side, with one suggested, and why, only when the difference is clear. The choice is yours. It cannot tell closed eyes
- 🧪 Labs: **When will it be full** and **Free-space map through time**
- Safer: files changed since the scan, and groups whose remaining file is gone, are left alone. Links out of a folder are never followed and cloud-only files are left out of scans. Windows asks first when a file is too big for the recycle bin
- Command line: `undo`, `grow`, `guard`, `junk --box`, `empty --box`; `similar` no longer needs Labs

## 1.8.0 (2026-12-25) — 새 이름 SpaceUp (옛 이름 StoraNow) · New name: SpaceUp (formerly StoraNow)
- **이름이 SpaceUp 으로 바뀌었습니다** (옛 이름 StoraNow). 설정과 기록은 그대로 이어집니다. 업데이트하면 바로 가기 이름도 함께 바뀝니다. 명령줄 이름은 `spaceup` 이고, `storanow` 도 계속 됩니다
- 새 아이콘과 새 시작 애니메이션, 새 포인트 색
- **업데이트한 뒤 다시 켜기** (설정 › 업데이트): 끄면 새 버전으로 바꾸기만 하고 앱을 다시 열지 않습니다

---
- **The app is now called SpaceUp** (formerly StoraNow). Your settings and records carry over, and the shortcuts are renamed when you update. The command is now `spaceup`; `storanow` keeps working
- New icon, new startup animation and a new accent colour
- **Reopen after updating** (Settings › Updates): when off, it only installs the new version and does not open the app again

## 1.7.0 (2026-12-24) — 새 테마 네 가지 · Four new themes
- **라이트 플러스 · 다크 플러스**: 미리 만든 색 묶음을 고르거나 색 · 모서리 · 간격을 바꿔 나만의 팔레트로 저장하고, 코드로 주고받을 수 있습니다 (설정 › 화면)
- **클로드 에디션 라이트 · 다크**: 드라이브 화면이 책처럼 정리되고, 검사 버튼은 스크롤해도 아래에 남아 있습니다
- 비어 있던 왼쪽 메뉴 아이콘을 채웠습니다
- 키보드로 버튼 · 목록 상자 · 슬라이더를 모두 다룰 수 있습니다
- 기본 테마는 그대로 자동(심플 라이트 · 심플 다크)입니다

---
- **Light Plus and Dark Plus**: pick a ready-made palette, or change colours, corners and spacing, save your own and share it as a code (Settings › Display)
- **Claude Edition light and dark**: drive details are laid out like a page in a book, and the scan button stays in reach while you scroll
- The side menu now has its icons, which were missing
- Buttons, drop-down lists and sliders all work from the keyboard
- The default stays Auto (Simple light / Simple dark)

## 1.6.0 (2026-12-22) — 부팅 애니메이션 · Startup animation
- **앱을 켤 때 짧은 부팅 애니메이션**: 저장소 원통이 쌓이고 빈 공간 점이 켜집니다. 이어서 로고 자리에서 원이 열리며 바로 앱 화면이 나옵니다 (약 1.5초)
- **끄기**: 설정 › 화면 의 부팅 애니메이션 항목. 클릭하거나 키를 누르면 그때만 건너뜁니다. Windows 의 애니메이션 효과를 꺼 두었으면 나오지 않습니다

---
- **A short startup animation**: the storage cylinder stacks up and its free-space dot lights, then a circle opens from the logo onto the app (about 1.5 s)
- **Turn it off** with the startup animation switch in Settings › Display. Click or press a key to skip it once. It does not play when animation effects are off in Windows

## 1.5.0 (2026-12-22) — 앱 안에서 업데이트 · In-app updates
- **StoraNow 업데이트 창**: 새 버전 확인 → 달라진 점 → 받기 → 설치 → 다시 열기까지 브라우저를 열지 않고 앱 안에서 끝납니다. StoraNow 에 맞는 안내가 나오고, '끝낼 때 설치' 와 '이 버전 건너뛰기' 를 고를 수 있습니다
- 설치 권한 요청을 취소하면 앱을 끄지 않고 지금 버전을 그대로 씁니다

---
- **StoraNow update window**: check, read what changed, download, install and reopen without leaving the app or opening a browser. It shows guidance written for StoraNow, plus "Install on exit" and "Skip this version"
- Cancelling the administrator prompt now leaves the app running on the current version

## 1.4.1 (2026-12-22) — 깜빡임 · 끊김 고침 · Flicker fixes
- **페이지를 바꿀 때 깜빡이던 것 고침**: 예전에는 덜 그려진 화면이 최대 0.1초 동안 조각조각 보였습니다. 이제 다 그린 뒤 한 번에 바뀝니다
- **창이 사라졌다 나타나지 않음**: 테마 · 언어 · 모니터 배율이 바뀔 때 새 창을 다 그린 뒤 바꿔 끼웁니다. 알림 영역에 있거나 최소화한 창은 저절로 튀어나오지 않고, 다른 프로그램(게임)을 쓰는 중이면 포커스를 가져오지 않으며, 최대화한 창은 그대로 최대화됩니다
- 게임 전체 화면 전환처럼 배율이 잠깐 바뀔 때 여러 번 다시 그리지 않음 · 같은 페이지를 다시 그려도 보던 자리 유지

---
- **No more flicker when switching pages**: half-drawn pages used to show for up to 0.1 s; the new page now appears all at once
- **The window no longer vanishes and comes back** when the theme, language or monitor scale changes. Hidden or minimized windows stay put, focus is not taken from the app or game you are using, and maximized windows stay maximized
- Brief scale changes (a game going full screen) no longer redraw the window several times; refreshing a page keeps your scroll position

## 1.4.0 (2026-12-18) — 처음 설정 마법사 · First-run setup
- **처음 설정 마법사**: 처음 켤 때 한 번 ① 모양 (테마 자동 · 심플 다크 · 심플 라이트, 언어 자동 · 한국어 · English) → ② 시작 · 업데이트 (자동 확인 · 닫을 때 자동 설치) → ③ 정리 방식 (휴지통으로 보내기, 안 쓰는 파일 기준 · 접근 시간, 중복 파일 남길 파일, 정크 정리 기본 항목) → ④ 제외할 폴더 → ⑤ 실험실 (실험 기능 · 시스템 튜닝은 원래의 경고 창을 그대로 거침) → ⑥ 요약
  - 단계마다 '건너뛰기' (그 단계는 바꾸지 않음) · '모두 건너뛰기', 마지막에 '시작하기'. 아무것도 고르지 않으면 설정 값을 하나도 쓰지 않음
  - 중간에 닫아도 다시 뜨지 않고, 업데이트로 이 버전을 처음 켠 기존 사용자에게는 뜨지 않음
  - **설정 › 처음 설정 › '처음 설정 다시'** 로 언제든 다시 열기
  - 키보드: Tab · ↑↓ 이동, Space 켜기/끄기, Enter 다음, PageUp 이전, Esc 닫기
---
- **First-run setup wizard**: shown once on first launch — ① Appearance (theme Auto / Simple dark / Simple light, language Auto / 한국어 / English) → ② Startup & updates (automatic checks, install when closing) → ③ Cleanup options (Recycle Bin, unused file threshold and access time, duplicate keep rule, default junk items) → ④ Excluded folders → ⑤ Labs (experimental features and system tuning still go through their original warning dialogs) → ⑥ Summary
  - 'Skip' on every step (leaves that step unchanged) and 'Skip all', 'Get started' at the end. If you choose nothing, no setting is written
  - Closing it halfway counts as seen, and existing users updating to this version don't see it
  - Reopen it any time from **Settings › First-run setup › Run first-run setup again**
  - Keyboard: Tab / ↑↓ move, Space toggles, Enter next, PageUp back, Esc close

## 1.3.1 (2026-12-18) — 업데이트 확인 · Update check
- 업데이트 확인이 사이트의 releases.json 을 먼저 읽어 GitHub 요청 한도(403)에 덜 걸립니다 (3시간 이내 정보는 그대로 쓰고, 아니면 GitHub 에 물어봄).
- '시스템 큰 파일' 에서 StoraNow 로 끈 최대 절전도 실험실 › 모두 되돌리기 · 앱 제거 때 다시 켭니다 (원래 켜져 있었을 때만).
---
- Update checks read the site's releases.json first, so they hit GitHub's rate limit (403) less often (data under 3 hours old is used as is, otherwise GitHub is asked).
- Hibernation turned off from 'Large system files' is turned back on by Labs › Restore all and on uninstall (only if it was on before).

## 1.3.0 — 2026-12-18
- 🧪 **실험실 › 디스크 상태** (읽기만 함): 한눈에 페이지에 디스크마다 SSD/HDD · 연결 방식 · 건강 · 온도 · 수명 사용량 · 켜진 시간 · 고치지 못한 읽기 오류
- 🧪 **실험실 › 시스템 튜닝** (기본 꺼짐, Windows 값을 바꿈): 켤 때 바꿀 값(키 · 값 이름 · 지금 값 → 새 값) · 생길 수 있는 문제 · 되돌리는 법을 보여 주고 '이해했고 켭니다' 를 눌러야 적용. 바꾸기 전 값을 저장해 두었다가 끄면 정확히 그대로 되돌림 (없던 값은 지움)
  - **NTFS 마지막 접근 시간 기록 끄기**: `HKLM\SYSTEM\CurrentControlSet\Control\FileSystem\NtfsDisableLastAccessUpdate` → 0x80000001 (다시 시작 후)
  - **NTFS 캐시 늘리기**: 같은 키 `NtfsMemoryUsage` → 2 (다시 시작 후)
  - **저장 공간 센스: 임시 파일만 자동 정리**: `HKCU\…\StorageSense\Parameters\StoragePolicy` 의 01 · 04 = 1, 08 · 32 = 0 (휴지통 · 받은 파일 자동 비우기 끔), 2048 = 0 (공간이 부족할 때)
- **실험실 › 모두 되돌리기**: 실험실이 바꾼 Windows 값을 모두 원래대로 되돌리고 실험 기능을 모두 끔. CLI `storanow labs [revert]`, 앱을 제거할 때도 자동으로 되돌림

---

- 🧪 **Labs › Disk health** (read-only): SSD/HDD, bus, health, temperature, wear, power-on hours and uncorrected read errors for each disk on the Overview page
- 🧪 **Labs › System tuning** (off by default, changes Windows values): turning one on shows the exact values (key, value name, current → new), possible problems and how to undo, and only applies after 'I understand, turn it on'. The original values are saved and restored exactly when you turn it off (values that didn't exist are removed)
  - **Turn off NTFS last access time updates**: `HKLM\SYSTEM\CurrentControlSet\Control\FileSystem\NtfsDisableLastAccessUpdate` → 0x80000001 (after restart)
  - **Larger NTFS cache**: `NtfsMemoryUsage` in the same key → 2 (after restart)
  - **Storage Sense: clean temporary files only**: in `HKCU\…\StorageSense\Parameters\StoragePolicy`, 01 and 04 = 1, 08 and 32 = 0 (no automatic Recycle Bin / Downloads cleanup), 2048 = 0 (when space runs low)
- **Labs › Revert all**: restores every Windows value Labs changed and turns off all experimental features. CLI `storanow labs [revert]`; also restored automatically on uninstall

## 1.2.0 — 2026-12-18
- **제외할 폴더**: 설정에서 고른 폴더(백업 · 작업 폴더 등)는 큰 파일 · 안 쓰는 파일 · 중복 · 빈 폴더 검사에서 빠지고, 지우거나 옮기지도 않습니다. 폴더 크기의 오른쪽 클릭 메뉴 '검사에서 제외', CLI `storanow exclude [add|remove DIR]`
- **옮기기**: 큰 파일 · 안 쓰는 파일에서 고른 파일을 다른 폴더 · 드라이브로 옮김 (남은 공간 확인, 같은 이름은 (2) 를 붙임)
- **파일 종류 거르기 · CSV 내보내기**: 큰 파일 · 안 쓰는 파일을 동영상 · 사진 · 음악 · 압축/디스크 이미지 · 설치 파일 · 문서 · 기타로 거르기, 큰 파일 · 안 쓰는 파일 · 중복 결과를 CSV 로 저장
- **중복 파일 남길 파일 규칙**: 자동 · 가장 오래된 것 · 가장 최근 것 · 경로가 가장 짧은 것 · 고른 폴더 안의 것
- **정리 기록**: 설정에 최근 정리 기록과 지금까지 확보한 공간 합계, 한눈에에도 합계 표시 (기록 보기 · 지우기)
- 🧪 **실험실** (설정, 기본 꺼짐): 비슷한 사진 찾기 · 폴더 NTFS 압축 · 시스템 큰 파일(최대 절전 · 페이지 · 스왑 파일 · 복원 지점, 최대 절전 끄기/켜기) · 열 때 정크 미리 검사. CLI `similar`, `compress` (실험실에서 켜야 함)

---

- **Excluded folders**: folders you pick in Settings (backups, work folders…) are skipped by large file, unused file, duplicate and empty folder scans and are never deleted or moved. 'Exclude from scans' in the Folder sizes right-click menu, CLI `storanow exclude [add|remove DIR]`
- **Move**: move selected large or unused files to another folder or drive (checks free space, adds (2) on name clashes)
- **File type filter & CSV export**: filter large and unused files by videos, photos, music, archives/disk images, installers, documents or other; save large, unused and duplicate results as CSV
- **Duplicate keep rules**: automatic, oldest, newest, shortest path, or the one inside a chosen folder
- **Cleanup history**: recent cleanups and total space freed in Settings, total also on Overview (open or clear history)
- 🧪 **Labs** (Settings, off by default): find similar photos, folder NTFS compression, large system files (hibernation, page and swap files, restore points; turn hibernation off/on), scan junk on open. CLI `similar`, `compress` (turn on in Labs first)

## 1.1.4 — 2026-12-18
- 고침: 다른 프로세스(명령 줄 · 관리자로 다시 실행 등)가 바꾼 설정을 켜져 있는 앱이 몰랐고, 나중에 저장하면서 그 값을 덮어쓰던 문제 (설정 파일이 바뀌면 다시 읽고, 저장 직전에도 다시 읽음)

## 1.1.3 — 2026-12-16
- 고침: 창을 열거나 페이지를 바꿀 때 잠깐 검은 화면 · 반쯤 그린 회색 칸으로 깨져 보이던 문제 (다 그린 뒤 한 번에 보이도록)

## 1.1.2 — 2026-12-11
- 설정 › 정보에 버그 리포트 버튼: 개인정보(사용자 이름 · 경로 · 이메일 · 토큰)를 가린 로그 ZIP 을 만들고, 기기 · 조건 · 오류 · 시각 · 원인 요약이 채워진 메일 창을 엽니다 (요약 복사도 가능)
- 이메일 · X · 후원 버튼 추가 (후원은 웹사이트의 후원 안내로 연결)
- 버그 리포트에 Windows '이 장치로 듣기'가 켜진 마이크 감지 포함 (방송 · 녹화에서 목소리가 울리는 원인)

## 1.1.1 — 2026-12-09
- 폴더 크기: 깊은 폴더(3단계 이상)의 ▸ 를 눌러도 펼쳐지지 않던 문제 고침 (클릭 위치를 그린 글꼴 · 여백 그대로 계산)
- 한눈에: 드라이브 카드 버튼 이름을 '폴더 크기' 로 맞춤

## 1.1.0 — 2026-12-09
- **폴더 크기** (TreeSize 처럼): 폴더 지도를 펼치는 나무로 바꿈. 크기 막대 · 크기 · 할당 크기 · 파일 · 폴더 수 · 상위 대비 % · 마지막 변경
- 보기 기준(크기 · 할당 크기 · 파일 수 · 비율 · 변화), 단위(자동 · GB · MB · KB), 최소 크기 필터, 폴더 이름 찾기
- 비교: 훑을 때마다 스냅숏을 남기고, 예전 스냅숏과 비교해 늘고 준 폴더를 봄
- 파일 종류별 합계, 가장 큰 파일 200개, CSV 내보내기
- CLI: `storanow tree <DIR> [--depth 2] [--min 100M] [--compare] [--types] [--files 20]`

## 1.0.1 — 2026-12-09
- 새 설치 프로그램: 나만 / 모든 사용자, 설치 위치 고르기, 바탕 화면 · 작업 표시줄 · Windows 로그인 시 실행 등록
- 웹사이트에서 설치 파일 · 포터블을 바로 받기, LauncherNow 에서 실행

## 1.0.0 — 2026-12-09
- 첫 출시: 정크 정리(14가지 + DISM 구성 요소 정리), 중복 파일(휴지통 · 하드 링크), 큰 파일, 안 쓰는 파일, 빈 폴더, 프로그램 크기, 폴더 지도
- CLI: drives · junk · large · unused · dupes · empty · size · programs (`--json`)
- 심플 다크 / 라이트(자동), 한국어 / English, 자체 자동 업데이트
