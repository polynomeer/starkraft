# 삼재 클라이언트

Godot 4.7 .NET판 프로젝트다. 규칙은 `core/`, 입력 규칙과 매치 진행은 `game.logic/`에 있고, 여기서는 그리기, 카메라, 엔진 이벤트 연결만 한다. 단계와 결정 사항은 [P2 계획](../docs/p2-client-plan.md)에 있다.

필요한 도구는 .NET SDK 10과 Godot 4.7 .NET판이다. 아래 명령의 `godot-mono`는 설치한 Godot 실행 파일로 바꾼다(macOS 예: `/Applications/Godot_mono.app/Contents/MacOS/Godot`). Godot은 Debug 빌드 결과를 읽으므로 코드를 고치면 먼저 빌드한다. 저장소를 처음 받았을 때는 `godot-mono --headless --path game --import`를 한 번 실행한다.

```bash
dotnet build game && godot-mono --path game
```

실제 마우스·키 이벤트로 클릭 좌표, 첫 운영(채집, 생산, 건설, 공격 이동), HUD 버튼과 미니맵, 창 크기별 배치, 재시작을 확인한다. 실패하면 종료 코드가 1이다.

```bash
godot-mono --headless --path game -- --input-test
```

P0와 같은 조건의 성능 측정이다. 다른 작업과 동시에 돌리지 않는다.

```bash
godot-mono --path game --resolution 1440x900 -- --bench 30 --bench-cam crowd
```

그 밖의 옵션은 `--seed N`, `--shot FILE.png --shot-after 초 --shot-show hall|army|menu|help`, `--bench-cam map`, `--units N`, `--out FILE.json`이다.
