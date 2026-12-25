# SpaceUp

(옛 이름: StoraNow · Formerly StoraNow)

**저장 공간 정리** — 정크 · 중복 · 큰 파일 · 안 쓰는 파일 · 빈 폴더 · 프로그램 크기 · 폴더 지도 + CLI.
**Storage cleaner for Windows** — junk, duplicates, large and unused files, empty folders, program sizes, folder map, plus a CLI.

**[🌐 웹사이트 · Website](https://kgy9948.github.io/SpaceUp/)** · [다운로드 · Download](../../releases/latest)

## 기능
- 정크 정리 14가지: 임시 파일(사용자 · Windows) · 휴지통 · 썸네일 캐시 · Windows 업데이트 받은 파일 · 배달 최적화 · 오류 보고서 · 오래된 Windows 기록 · 메모리/크래시 덤프 · 브라우저 캐시 · 앱 캐시 · 셰이더 캐시 · 개발 도구 캐시 · Windows.old, + DISM 구성 요소 정리
- 중복 파일: 크기 → 앞뒤 64KB → 전체 MD5 (병렬). 자동 선택, 휴지통 / 하드 링크로 합치기
- 큰 파일 · 안 쓰는 파일(마지막 수정 기준, 접근 시간 선택) · 받은 파일 폴더의 오래된 설치 파일
- 폴더 크기 (TreeSize 처럼): 펼치는 나무 · 크기 막대 · 할당 크기 · 파일 · 폴더 수 · 상위 대비 % · 마지막 변경, 보기 기준 · 단위 · 최소 크기 · 이름 찾기, 예전 스냅숏과 비교, 파일 종류 · 큰 파일 200개, CSV 내보내기
- **되돌림 상자**: 지운 파일을 같은 드라이브에 14일(3~90일) 맡아 두고, 원래 자리 · 시간 · 속성 그대로 되돌리기. 얼마를 언제까지 맡고 있는지 표시, 기한이 지나도 묻고 비움
- 지우기 전 미리 열기 (사진 · 글 · zip 목록 · 프로그램 정보), 지울 때마다 상자 · 휴지통 · 바로 삭제 고르기
- 지난주와 비교: 늘어난 만큼을 가장 깊은 폴더에 한 번씩만 짚기, 새로 생김 · 옮김 구별
- 폴더 지킴이: 폴더마다 한도와 까닭, SpaceUp 을 열 때 재서 알리기만 함
- 닮은 사진 고르기: 나란히 비교, 차이가 분명할 때만 한 장 추천 (고르는 것은 직접)
- 빈 폴더: 파일이 하나도 없는 폴더(빈 폴더만 든 것 포함)를 찾아 휴지통으로. 숨김 · 시스템 · .git 같은 프로그램 폴더는 건드리지 않음
- 프로그램 크기 · 마지막 사용(Prefetch) · 바로 제거
- 제외할 폴더 (검사 · 지우기 · 옮기기에서 빼기), 큰 · 안 쓰는 파일을 다른 드라이브로 옮기기, 파일 종류 거르기, CSV 내보내기, 중복 파일 남길 파일 규칙, 정리 기록 · 확보한 공간 합계
- 🧪 실험실 (기본 꺼짐): 언제 꽉 차나 · 빈 공간 지도 시간 여행 · 폴더 NTFS 압축 · 시스템 큰 파일(최대 절전 · 페이지 파일 · 복원 지점) · 열 때 정크 미리 검사 · 디스크 상태
- 🧪 시스템 튜닝 (기본 꺼짐, 켤 때 경고 · 원래 값 백업 · 정확히 되돌리기): NTFS 마지막 접근 시간 기록 끄기 · NTFS 캐시 늘리기 · 저장 공간 센스로 임시 파일만 자동 정리. 설정 › 실험실 › 모두 되돌리기, `spaceup labs revert`, 제거할 때 자동 복원
- FindFirstFileEx 대량 읽기 + 다중 스레드로 수십만 파일도 몇 초, 긴 경로 지원, 바로 가기 폴더(재분석 지점)는 따라가지 않음
- 처음 설정 마법사 (처음 켤 때 한 번): 모양 → 시작 · 업데이트 → 정리 방식 → 제외할 폴더 → 실험실 → 요약. 단계마다 건너뛰기, 키보드로 조작, 설정 › 처음 설정 다시
- 심플 다크 / 심플 라이트(시스템 따름), 한국어 / English, 자체 자동 업데이트
- 설정 › 정보: 버그 리포트(개인정보를 가린 로그 ZIP + 요약이 채워진 메일) · 이메일 · X · 후원

## CLI
```
spaceup drives
spaceup junk [--clean] [--only temp,browser] [--all] [--box]
spaceup large [DIR…] [--min 100M] [--top 50]
spaceup unused [DIR…] [--days 365] [--min 10M] [--access]
spaceup dupes [DIR…] [--min 1M]
spaceup size <DIR> [--top 20]
spaceup tree <DIR> [--depth 2] [--min 100M] [--compare] [--types] [--files 20]
spaceup programs
spaceup empty [DIR…] [--delete] [--box]
spaceup undo [restore|purge|keep ID] [--to DIR]
spaceup grow [DIR] [--record]
spaceup guard [add DIR --limit 20G --why "…" | remove DIR | check]
spaceup exclude [add|remove DIR]
spaceup similar [DIR…] [--dist 6]
spaceup compress <DIR> [--lzx] [--undo]  (🧪 실험실)
spaceup labs [revert]                    (🧪 시스템 튜닝 상태 · 모두 되돌리기)
공통: --json  -q  -y
```

## 앱 성격
| 항목 | SpaceUp |
|---|---|
| 관리자 권한 | O (필수) |
| 자동 실행 | X |
| NowDock 실행 버튼 | O |
| NowDock 관리 · 업데이트 | O · O |
| 앱 자체 자동 업데이트 | O |
| 추가 테마 · 클로드 에디션 | O · O |
| CLI | O |

## 빌드
.NET SDK 6 이상: `dotnet build -c Release` → `bin\Release\SpaceUp.exe` (.NET Framework 4.8, 런타임 설치 불필요).
공용 코드 `src\Kit` 는 NowKit(NAMU.LABS 공용 UI · 업데이트 · CLI)에서 옵니다.

## 시험
`dotnet build tests -c Release -o out` 뒤 `out` 에 빈 `portable.txt` 를 두고 `out\SpaceUpTests.exe <새 폴더>`. 시험이 만든 폴더 밖은 지우지도 옮기지도 못하게 막혀 있습니다.

## English
SpaceUp removes files that are safe to delete (temp files, caches, update leftovers, dumps, Windows.old), finds duplicates (recycle or merge as hard links), large and long-unused files and empty folders, shows program sizes with last use, and maps folder sizes. A first-run setup wizard (appearance, updates, cleanup options, excluded folders, Labs) can be reopened from Settings. Fast multi-threaded scanning, long path support, Windows 10/11, ~0.3 MB.

New in 1.9: an undo box that puts removed files back in the same place with the same dates, a look inside files before deleting, a comparison with last week, folder limits with a reason, and side-by-side picking of similar photos.

Themes: Auto, Simple light/dark, Light Plus / Dark Plus with palettes you can make and share, and Claude Edition light/dark with its own layout.

MIT License · NAMU.LABS
