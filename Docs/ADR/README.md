# ADR (Architecture Decision Records)

- ADR-001~562: [Handover.md](../Handover.md) 부록 B.1. 001~141은 요약 복원, 142~357은 원문 미확보(예약), 358~562는 제목 확인. 이 폴더에 다시 옮기지 않는다.
- ADR-563 이후: 이 폴더에 개별 파일로 기록한다. 형식은 Handover 5절의 ADR record(Id, Title, Status, SourceStep, Context, Decision, Alternatives, Consequences, Related, Supersedes, ValidationEvidence)를 따르고, 해당 없는 항목은 생략한다.

| ID | 제목 | Status | 날짜 |
|---|---|---|---|
| [ADR-563](ADR-563.md) | Application 어셈블리도 엔진 참조 금지 | Validated | 2026-11-25 |
| [ADR-564](ADR-564.md) | Unity 타입 이름 충돌 처리: 전체 이름 사용 | Accepted | 2026-11-25 |
| [ADR-565](ADR-565.md) | PlayMode 테스트 어셈블리는 M1에서 생성 | Validated | 2026-11-25 (생성 2026-11-26) |
| [ADR-566](ADR-566.md) | Git LFS 대상에 일반 이미지(.png/.jpg) 포함 | Accepted | 2026-11-25 |
| [ADR-567](ADR-567.md) | Universal 3D 템플릿 정리 범위 | Accepted | 2026-11-25 |
| [ADR-568](ADR-568.md) | asmdef 공통 설정과 추가 금지 방향 | Validated | 2026-11-25 |
| [ADR-569](ADR-569.md) | Bootstrap 최소 씬, LifetimeScope 계약, Manual DI 규칙 (M0) | Accepted | 2026-11-25 |
| [ADR-570](ADR-570.md) | 순수 .NET headless smoke 프로젝트 (Tools/Headless) | Validated | 2026-11-25 |
| [ADR-571](ADR-571.md) | Mac에서 Windows Development Build 경로 (M0) | Accepted | 2026-11-25 |
| [ADR-572](ADR-572.md) | M1 1인칭 이동·카메라·입력과 테스트 방 | Validated (조작감 미확인) | 2026-11-26 |
| [ADR-573](ADR-573.md) | Entity ID와 GameObject 연결 등록부 (M1) | Validated | 2026-11-26 |
| [ADR-574](ADR-574.md) | M1 물건 상태 저장소 범위와 Editor Bootstrap 자동 생성 | Validated (직접 플레이 미확인) | 2026-11-26 (구현 2026-12-02) |
| [ADR-575](ADR-575.md) | M1 물리 결과 제출 (PhysicsObservation) | Validated | 2026-12-03 |
| [ADR-576](ADR-576.md) | M1 시간 배율 초기 측정 | Validated (측정 기록, 배율 결정 아님) | 2026-12-04 |
| [ADR-577](ADR-577.md) | M2 WorldState 골격, Entity ID 범위, WorldChangeSet 원자적 Commit | Validated | 2026-12-04 |
| [ADR-578](ADR-578.md) | M2 GameTime, GameClock, SimulationCoordinator 골격 | Validated | 2026-12-04 |
| [ADR-579](ADR-579.md) | M2 Command 처리 경로, Phase 골격, 세계 이벤트 전달 | Validated (예외·frame pass는 ADR-580에서 보완) | 2026-12-05 |
| [ADR-580](ADR-580.md) | M2 Event Scheduler와 정확한 이벤트 경계 | Validated | 2026-12-05 |
| [ADR-581](ADR-581.md) | M2 Session/Loop 골격, 초기 세계, 선택 중 시간 정지(hold), Actor 검사 | Validated (시작 방 씬·정식 정의 Bootstrap은 이후) | 2026-12-05 |
| [ADR-582](ADR-582.md) | M2 능력 정의와 시작 방 선택, 초기 효과 틀 | Validated (실제 초기 효과는 5단계부터) | 2026-12-05 |
| [ADR-583](ADR-583.md) | M2 염력(AB_009) 발동: 물건 질량, 능력 발동 기록, 점유와 분리된 조작 | Validated (조작감·직접 플레이 미확인) | 2026-12-05 |
| [ADR-584](ADR-584.md) | M2 AB_009 초기 효과와 1회성 물리 효과 요청 | Validated (시작 방 씬 확인은 이후) | 2026-12-05 |
| [ADR-585](ADR-585.md) | M2 회차 종료(사망·자발적 재시작)와 다음 회차 전환, 이전 회차 격리 | Validated (저장·복구는 7단계, 실제 사고는 M3) | 2026-12-06 |
| [ADR-586](ADR-586.md) | M2 주인공 지식과 회차 간 지식 계승 (최소 범위) | Validated (실제 지식 획득은 M3) | 2026-12-06 |
| [ADR-587](ADR-587.md) | M2 회차별 서비스 구성과 임시 회차 조작 키(F9·F10) | Validated (직접 플레이 미확인) | 2026-12-06 |
| [ADR-588](ADR-588.md) | M2 세션 전체 스냅샷, 안정 경계, 실행 세대, JSON 직렬화 | Validated (Delta·마이그레이션은 범위 밖) | 2026-12-06 |
| [ADR-589](ADR-589.md) | M2 저장 세대 파일 저장소: commit 순서, HEAD 복구, 형식 버전 | Validated (전원 차단·Windows NotRun) | 2026-12-06 |
| [ADR-590](ADR-590.md) | M2 회차 전환 저장(A·C)과 Unity 임시 저장 키(F5·F8) | Validated (직접 플레이 미확인) | 2026-12-06 |
| [ADR-591](ADR-591.md) | M2 AB_007 기술 실험: 격리된 예측 sandbox | Validated (실험 범위. 능력 발동·지식 병합·UI는 이후) | 2026-12-06 |
| [ADR-592](ADR-592.md) | M2 AB_001 기술 실험: 단일 physics scene에서 물체별 정지·감속 | Validated (실험 결과. Domain 시간 정책은 이후) | 2026-12-06 |
| [ADR-593](ADR-593.md) | M3 NPC 기본 일과·논리 이동·활동, phase 1/5와 저장·예측 연결 | Validated (1단계 자동 검증. 화면 표현은 이후) | 2026-12-07 |
| [ADR-594](ADR-594.md) | M3 관찰·주장·출처, 메시지 전달/읽기, 지식 계승·저장 | Validated (논리 기능 자동 검증. UI·목격 등은 이후) | 2026-12-08 |
| [ADR-595](ADR-595.md) | M3 자율 판단·정보 협력 목표·NPC 경험 기억·방향별 신뢰 | Validated (논리 기능 자동 검증. 물리 사고·목격·UI는 이후) | 2026-12-08 |
| [ADR-596](ADR-596.md) | M3 실제 화분 낙하·접촉 기반 부상 | Validated (실제 물리·저장 자동 검증. 인과 연결/플레이 장면은 이후) | 2026-12-08 |
| [ADR-597](ADR-597.md) | M3 치료·일정·약속·정보 전달의 인과 연결 | Validated (5단계 자동 검증. 목격·플레이 장면은 이후) | 2026-12-08 |
| [ADR-598](ADR-598.md) | M3 화분 사고·인과 흐름의 전용 플레이 장면 | Validated (6단계 자동 검증. 직접 플레이 NotRun) | 2026-12-08 |
| [ADR-599](ADR-599.md) | M3 조건부 예정 사건과 정식 사건 정의 테이블 | Validated (7단계 자동 검증. 정식 사건 장소·조건·효과 미작성) | 2026-12-08 |
| [ADR-600](ADR-600.md) | M3 목격 규칙·구조 신뢰와 통합 검증 행렬 | Validated (8단계 자동 검증. 직접 플레이 NotRun) | 2026-12-08 |
| [ADR-601](ADR-601.md) | M4 1단계 시작 방과 능력 선택, Bootstrap의 정식 정의 전환 | Validated (1단계 자동 검증. 직접 플레이·한글 글꼴 표시 NotRun) | 2026-12-09 |
| [ADR-602](ADR-602.md) | M4 플레이어 위치·자세의 세계 상태와 저장·복원 | Validated (2단계 자동 검증. 직접 플레이·지역 전환은 이후) | 2026-12-09 |
| [ADR-603](ADR-603.md) | M4 두 지역의 Additive Streaming과 물건 상태 보존 | Validated (3단계 자동 검증. 직접 플레이·성능/장기 누수 검증은 이후) | 2026-12-09 |
| [ADR-604](ADR-604.md) | M4 HUD·관찰자 범위의 노트·Session 메모 | Validated (4단계 자동 검증. 직접 플레이·IME NotRun) | 2026-12-09 |
| [ADR-605](ADR-605.md) | M4 테스트용 미스터리: 문서·증언·목격, 증거 상태와 플레이어 가설 | Validated (5단계 자동 검증. 직접 플레이 NotRun) | 2026-12-10 |
| [ADR-606](ADR-606.md) | M4 최소 도시 활동: 테스트 가게, 돈 원장, 근무와 구매 | Validated (6단계 자동 검증. 직접 플레이 NotRun) | 2026-12-10 |
| [ADR-607](ADR-607.md) | M4 테스트 엔딩과 Day 3 이후 계속: 테스트 사고, 엔딩 기록, 매일 근무, 개발용 빠른 진행 | Validated (7단계 자동 검증. 직접 플레이 NotRun) | 2026-12-11 |
| [ADR-608](ADR-608.md) | M4 두 회차 통합 검증과 직접 플레이 기록 | Validated (8단계 자동 검증. 직접 플레이 만족 피드백 수신, QG_007 판단 보류) | 2026-12-14 |
| [ADR-609](ADR-609.md) | M5 1단계: 주인공 관찰 범위의 미래 예측 결과 | Validated (계산 결과 경계. 실제 발동·초기 효과·UI는 후속) | 2026-12-14 |
| [ADR-610](ADR-610.md) | M5 AB_007 실제 발동·초기 효과·예지 UI | Validated (2단계 자동 검증. 직접 조작감·한글/IME·Windows NotRun) | 2026-12-15 |
| [ADR-611](ADR-611.md) | AB_007 예지 노트·메모/가설 출처·저장·회차 계승 | Validated (3단계 자동 검증. 직접 조작감·한글/IME·Windows NotRun) | 2026-12-16 |
| [ADR-612](ADR-612.md) | AB_008 바람 조작·초기 바람·실제 물리/목격·저장·UI | Validated (4단계 자동 검증. 직접 조작감·한글/IME·Windows NotRun) | 2026-12-16 |
| [ADR-613](ADR-613.md) | AB_001 시간 조작: 조준한 물체 하나의 정지·재개·저장·UI | Validated (5단계 자동 검증. 직접 조작감·한글/IME·Windows NotRun) | 2026-12-16 |
| [ADR-614](ADR-614.md) | AB_002 투시: 얇은 장애물 너머의 윤곽과 실제 목격·저장·UI | Validated (6단계 자동 검증. 직접 조작감·한글/IME·Player 빌드·Windows NotRun) | 2026-12-16 |
| [ADR-615](ADR-615.md) | AB_004 기억 탐색: NPC가 실제로 겪은 일의 흐릿한 단편·저장·UI | Validated (7단계 자동 검증. 직접 조작감·한글/IME·Windows NotRun) | 2026-12-17 |
| [ADR-616](ADR-616.md) | AB_003 과거 관찰: 그 자리에 실제로 있었던 일의 잔상·저장·UI | Validated (8단계 자동 검증. 직접 조작감·한글/IME·Player 빌드·Windows NotRun) | 2026-12-17 |
| [ADR-617](ADR-617.md) | AB_006 투명화: 모습은 감추고 발소리와 몸은 남김, 혼자일 때의 행동·저장·UI | Validated (9단계 자동 검증. 직접 조작감·한글/IME·Player 빌드·Windows NotRun) | 2026-12-17 |
| [ADR-618](ADR-618.md) | AB_005 전자기기 제어: 조명·CCTV·차단기의 실제 상태, 일어난 일만 남는 CCTV 기록·저장·UI | Validated (10단계 자동 검증. 직접 조작감·한글/IME·Player 빌드·Windows NotRun) | 2026-12-17 |
| [ADR-619](ADR-619.md) | 자료 제출과 입증: 손에 든 실제 자료만 근거, 서로 다른 작성자 2명, 조사원의 판단·저장·UI | Validated (11단계 자동 검증. 직접 조작감·한글/IME·Player 빌드·Windows NotRun) | 2026-12-17 |
| [ADR-620](ADR-620.md) | 대체 자료: 행인의 메모를 더해 셋 중 서로 다른 작성자 2명이면 입증 | Validated (12단계 자동 검증. 직접 조작감·한글/IME·Player 빌드·Windows NotRun) | 2026-12-17 |
| [ADR-621](ADR-621.md) | 추리 보드: 아는 정보를 4개까지 나란히 비교, 겹치는 출처만 알리고 판정하지 않음 | Validated (13단계 자동 검증. 직접 조작감·한글/IME·Player 빌드·Windows NotRun) | 2026-12-17 |
| [ADR-622](ADR-622.md) | 점프: Space로 땅에서 한 번, 0.55 m. 모서리에 스친 것은 착지로 보지 않음 | Validated (14단계 자동 검증. 직접 조작감·Player 빌드·Windows NotRun) | 2026-12-18 |
| [ADR-623](ADR-623.md) | CCTV 기록 카드: 녹화를 실제 물건에 담아 제출, CCTV를 출처 1개로 셈·저장·UI | Validated (15단계 자동 검증. 직접 조작감·한글/IME·Player 빌드·Windows NotRun) | 2026-12-21 |
| [ADR-624](ADR-624.md) | 전해 들은 증언: 주민은 정오부터 침묵, 07:33에 들은 이웃이 옮김. 증언 1개로만 셈·저장·UI | Validated (16단계 자동 검증. 직접 조작감·한글/IME·Player 빌드·Windows NotRun) | 2026-12-21 |
| [ADR-625](ADR-625.md) | 9개 능력 공통 계약(선택·초기 효과·교차 거부·저장·초기화)과 9개 선택 × 3경로의 능력 미사용 입증. cost·cooldown·interrupt는 Blocked | Validated (17단계 자동 검증. 직접 플레이 NotRun) | 2026-12-22 |
| [ADR-626](ADR-626.md) | M5 종료 판단: Handover M5 완료 기준의 자동 검증 완료, 직접 플레이 확인표 11개 NotRun·QG_007 보류로 종료 보류. 정식 E/M·cost·cooldown·interrupt는 범위 밖 | Accepted (문서 결정. 테스트 실행 없음) | 2026-12-22 |
| [ADR-627](ADR-627.md) | M6 1단계: GDD 7.3의 9구역 정의(02 주거지역만 시작 방·골목 Site), 계산으로 얻는 `LocationRef`, 위치 → 구역 조회, 저장 버전 유지 | Validated (1단계 자동 검증) | 2026-12-22 |
| [ADR-628](ADR-628.md) | M6 2단계: 05 항구 테스트 길·광장, Site 사이 portal과 최단 걷는 경로, 3번째 streaming 지역·문 장벽, 저장 버전 유지 | Validated (2단계 자동 검증. 직접 플레이 NotRun) | 2026-12-22 |
| [ADR-629](ADR-629.md) | M6 3단계: 시설의 영업·잠금·문 분리와 계산하는 출입 허가, 항구 테스트 창고와 창고지기, 세계 v25·Main v20 | Validated (3단계 자동 검증. 직접 플레이 NotRun) | 2026-12-22 |
| [ADR-630](ADR-630.md) | M6 4단계: NPC가 도시 경로(portal)로 걷기, 생활 정의에서 일과 생성(창고지기 출퇴근), SLOD0/SLOD2 인계, 세계 v26·Main v21 | Validated (4단계 자동 검증. 직접 플레이 NotRun) | 2026-12-23 |
| [ADR-631](ADR-631.md) | M6 5단계: 계좌·거래·멱등 키 원장, 테스트 상점 이전, 창고지기 고용·근무 기록·급여 의무(20:00 정산), 세계 v27·Main v22 | Validated (5단계 자동 검증. 직접 플레이 NotRun) | 2026-12-23 |
| [ADR-632](ADR-632.md) | M6 6단계: 무단 침입(실제 범죄)·창고지기 목격·10분 지연 신고·테스트 순경 사건·실제 걷는 출동 분리, 체포·구금은 7단계, 세계 v28·Main v23 | Validated (6단계 자동 검증. 직접 플레이 NotRun) | 2026-12-23 |
| [ADR-633](ADR-633.md) | M6 7단계: 이름 지은 용의자를 순경이 직접 보고 다가가 체포, 테스트 유치실 연행(세계가 플레이어를 옮김)·구금 2시간·벌금(원장, 모자라면 미납)·석방, 세계 v29·Main v24 | Validated (7단계 자동 검증. 직접 플레이 NotRun) | 2026-12-23 |
| [ADR-634](ADR-634.md) | M6 8단계: 버스 1노선(05 항구 광장 ↔ 01 테스트 정류장 300 m), 시각표로 계산하는 위치, 탑승·요금·좌석을 한 change로, 걷는 길, 도착지 Region pin, 세계 v30·Main v25 | Validated (8단계 자동 검증. 직접 플레이 NotRun) | 2026-12-23 |
| [ADR-635](ADR-635.md) | PlayerMotor 튕김 수정: 겹침에서 밀려난 이동을 다음 프레임 속도로 이어받지 않음, 좌표 반올림 범위의 차이는 충돌로 보지 않음 | Validated (자동 검증. 직접 플레이 NotRun) | 2026-12-23 |
| [ADR-636](ADR-636.md) | M6 9단계: 부하 측정(논리 NPC 20~20,000, Day 100, 100회 reset, Mac Player 1080p)과 한 회차 통합 검증. 게임 코드 변경 없음 | Validated (측정·자동 검증. Windows·직접 플레이 NotRun) | 2026-12-23 |
| [ADR-637](ADR-637.md) | M6 종료 판단: 완료 기준의 자동 검증·Mac 부하 측정 완료, 직접 플레이 확인표 7개(68개 항목) NotRun으로 종료 보류. 정식 장소·정책·재판은 범위 밖 | Accepted (문서 결정. 테스트 실행 없음) | 2026-12-23 |
| [ADR-638](ADR-638.md) | 버스 끊김 수정: 화면의 버스를 뒤쫓는 보간 대신 이 프레임의 게임 시각으로 시각표에서 계산. 규칙은 확정된 시각만 사용 | Validated (자동 검증·스크립트 주행. 직접 플레이 NotRun) | 2026-12-24 |
| [ADR-639](ADR-639.md) | 버스를 볼 때 염력으로 띄운 물건은 가리는 것으로 보지 않음: 버스 문 앞 E가 줍기 대신 탑승 거부 안내를 냄 | Validated (자동 검증·스크립트 플레이. 직접 플레이 NotRun) | 2026-12-24 |
| [ADR-640](ADR-640.md) | M6 후속: 급여 확인을 계약별 색인으로(5,000명 p50 23.5 → 1.2 ms), 장면 로딩 시간에 기대던 PlayMode 검사 수정. 규칙·저장 형식 유지 | Validated (자동 검증·Mac 측정. Windows NotRun) | 2026-12-24 |
| [ADR-641](ADR-641.md) | M7 1단계: GDD의 정식 증거 35·미스터리 7·입증 주장 4·메인 엔딩 12를 데이터 표로(비공개). M6 종료 보류 유지 | Validated (자동 검증. 게임에서 쓰는 곳 없음) | 2026-12-24 |
| [ADR-642](ADR-642.md) | M7 2단계: 시작 방의 휴대폰(E_001~003)과 수첩(E_004), 한 물건에 기록 여러 개, 능력 선택 전 읽기, 자기 기록의 출처. Main v26 | Validated (자동 검증. 직접 플레이 NotRun) | 2026-12-24 |
| [ADR-643](ADR-643.md) | M7 3단계: 도시 구역의 정식 배치(약 750 m × 500 m, 해원의 임시 거처 08 민박)와 3-1(02 서쪽 주택가·01, 인물 4명) 구현 | 배치 Accepted, 3-1 Validated (직접 플레이 NotRun) | 2026-12-24 |
| [ADR-644](ADR-644.md) | M7 3-2: 구시가지, 해안, 해원 집의 자리, 가게 3곳과 주인 3명. 해원은 4단계로. Main v28 | Validated (자동 검증. 직접 플레이 NotRun) | 2026-12-24 |
| [ADR-645](ADR-645.md) | M7 3-3: 의료 구역(04)과 백림 가문 거주지역(06), 백정헌·백서진의 일과, 날마다 다른 일과. Main v29 | Validated (자동 검증. 직접 플레이 NotRun) | 2026-12-24 |
| [ADR-646](ADR-646.md) | M7 3-4: 백림해운 본사(05), 북쪽 산악(07), 도시 외곽(09), 백태산·백도현의 일과. 박진수는 4단계로. Main v30 | Validated (자동 검증. 직접 플레이 NotRun) | 2026-12-24 |
| [ADR-647](ADR-647.md) | M7 4단계 범위안: 정식 사건을 4-1 만남, 4-2 연락, 4-3 예정 사고, 4-4 자료 소실로 나눔. 4-1은 한재욱과 EVT_003·004·005·007. Main v31 | 4-1 Validated (자동 검증. 직접 플레이 NotRun). 4-2는 ADR-648, 4-3은 ADR-649. 4-4는 ADR-650 | 2026-12-28 |
| [ADR-648](ADR-648.md) | M7 4-2: 윤해원을 민박에 두고 EVT_006(한재욱 연락 두절)과 EVT_008(정미숙에게 가는 소식)을 만든다. 장면과 화면 변화 없음. Main v32 | Validated (자동 검증. 직접 플레이 NotRun) | 2026-12-28 |
| [ADR-649](ADR-649.md) | M7 4-3: 박진수, 대로를 달리는 차, EVT_010 예정 사고, END_001 기록. 테스트 사고는 본편에서 뺐다. 장면 변경 없음. Main v33 | Validated (자동 검증. 직접 플레이 NotRun) | 2026-12-28 |
| [ADR-650](ADR-650.md) | M7 4-4: 기록보관소를 열고 E_010·E_023을 둔다. 백정헌이 Day 2 16:00에 E_010을 없애는 EVT_009, 미리 옮기면 취소. 없어진 물건 상태, 작성자 없는 자료. 세계 v31·Main v34 | Validated (자동 검증. 직접 플레이 NotRun) | 2026-12-28 |
| [ADR-651](ADR-651.md) | M7 5단계 범위안: 대화·증거·입증을 5-1~5-5로 나눔. 5-1은 최은주·장현우·정미숙과의 대화, E_007·E_009, 사진에서 기록보관소까지의 첫 단서 사슬. 세계 v32·Main v35 | 5-1 Validated (자동 검증. 직접 플레이 NotRun). 5-2~5-5는 승인 전 | 2026-12-29 |
| [ADR-652](ADR-652.md) | M7 5-2 범위안: 과거의 자료와 증인을 5-2-1 산, 5-2-2 기록과 수사, 5-2-3 가문의 사업으로 나눔. 5-2-1은 보호시설·산장·신문사 앞, E_008·012·015·017·021, 백태산 | 5-2-1 Validated (직접 플레이 NotRun), 나머지 Proposed | 2026-12-29 |
| [ADR-653](ADR-653.md) | M7 5-2-2 범위안: 병원의 사망 기록, 정미숙의 편지와 진술서, 강태석의 수사 보고서(E_011·013·016·025), 대화 주제 최대 8개 | Validated (직접 플레이 NotRun) | 2026-12-29 |
| [ADR-654](ADR-654.md) | M7 5-2-3 범위안: 가문의 사업. 저택의 거실, 보호재단과 백림해운의 자료(E_018·019·020·022), 백서진과 백도현의 대답 | Validated (직접 플레이 NotRun) | 2026-12-29 |
