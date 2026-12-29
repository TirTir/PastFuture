# Past, Future — 진행 현황

- 갱신: 2026-12-29
- 현재 단계: 로드맵 17 핵심 게임플레이 프로토타입 / **M0 개발 환경 종료** (실제 Windows 실행은 이월, 2026-11-26 사용자 결정) → **M1 1인칭 기본** (자동 검증 완료, 직접 플레이 확인 대기) → **M2 TimeLoop Core (진행 중, 2026-12-04 사용자 지시로 M1 종료 전에 시작. 8단계까지 자동 테스트 완료, 염력 조작감·회차 키·F5/F8 직접 확인 대기)** → **M3 Causal Simulation** (8단계 자동 검증 완료, 직접 플레이 확인 대기) → **M4 Vertical Slice (진행 중, 2026-12-09 시작. 1~8단계 자동 검증 완료, 직접 플레이·QG_007 확인 대기)** → 로드맵 18 **M5 능력·추리 확장 (1~17단계 자동 검증 완료, 직접 플레이 확인 전까지 종료 보류, ADR-626)** → **M6 도시·자유생활 (2026-12-22 시작, 1~9단계 자동 검증·부하 측정 완료, 직접 플레이 확인 전까지 종료 보류, ADR-637)** → **M7 첫 시나리오 (2026-12-24 1단계 정식 콘텐츠 표만 완료, ADR-641)**
- 규칙: 실제 실행 근거(명령, 결과, 커밋)가 있는 항목만 완료로 적는다. 근거가 없으면 NotRun 또는 미확인이다.
- **M3 1단계 NPC 기본 일과**: 2026-12-07 범위 승인 후 논리 이동·활동·저장·회차 격리·예측 연결의 자동 검증 완료(43452b5, ADR-593). M1·M2 직접 플레이 확인은 계속 대기한다.
- **M3 2단계 지식·정보 전달**: 2026-12-07~08 관찰·주장·출처, 전송/전달/읽기, 관찰자 범위, 저장·계승·예측 격리의 자동 검증 완료(43452b5, ADR-594). UI·목격·신뢰도·대화 AI는 이후이다.
- **M3 3단계 판단·기억·관계**: 2026-12-08 범위·세계 v4 정책 승인 후, NPC 자율 정보 요청·읽기·공유/보류, 경험 기억·방향별 신뢰, 저장·회차·예측 격리의 자동 검증 완료(43452b5, ADR-595). 물리 사고·목격·UI는 이후이다.
- **M3 4단계 실제 화분 사고**: 2026-12-08 범위·세계 v5 정책 승인 후 실제 Rigidbody 낙하·접촉 기반 부상과 NPC 일과 중단, 개입·중복 방지, 낙하/염력 중 파일 저장·복원, 회차·예측 격리를 구현했다(43452b5, ADR-596). 자동 검증 완료이며 병원·약속·목격 전파·전용 플레이 장면은 후속이다.
- **M3 5단계 인과 연결**: 2026-12-08 ADR-597 승인 후 화분 부상 → 치료 요청·시간에 따른 이송/치료/회복 → 일정 override와 실제 복귀 이동 → 약속 성립/불발 → 자료 전송/전달/읽기, phase 3 상태 반응과 실제 인과 trace, 세계 v6 저장·회차·예측 격리를 구현했다(43452b5, ADR-597). 자동 검증 완료이며 목격·구조 신뢰·전용 플레이 장면은 후속이다.
- **M3 6단계 전용 플레이 장면**: 2026-12-08 범위 승인("이 범위로 구현") 후 Editor 생성 장면 `M3_CausalChain`(NPC 2명·화분·약속 장소·병원 표시·1인칭 rig), 장면 이름별 시작 정의(`CausalChainPlayContent`, 낙하 07:00:30·배율 1), F3 개발용 overlay·Console 로그, 실제 장면 PlayMode 6개를 구현했다(8017c4e, ADR-598). 자동 검증 완료이며 직접 플레이(화분 조준·염력 개입·overlay)는 사용자 확인 대기이다.
- **M3 7단계 조건부 예정 사건·정식 정의 테이블**: 2026-12-08 사용자 승인("권장안대로 구현") 후 참여자·전제조건·취소 조건·window로 실제 세계 상태에 따라 실행/대기/취소/만료되는 예정 사건(phase 4 gate, 평가 기록, trace, 세계 v7 저장, 예측 동일 규칙)과 NPC_002~016 고정 ID(2~16)·EVT_002~010 원문 행(Unauthored, 일정 미등록)을 구현했다(974f897, ADR-599). 자동 검증 완료이며 정식 사건의 장소·조건·효과, EVT_010 사고, 목격은 후속이다.
- **M3 8단계 목격·통합 검증**: 2026-12-08 사용자 승인("권장안대로 진행") 후 거리·가림막 목격 규칙, 낙하·부상·염력 자극과 실제 목격자 관찰, 낙하 중 염력을 본 목격자의 구조 신뢰 +5(실제 부상 없을 때 한 번), 세계 v8 저장, 개입 3종 × 목격 배치 4종 행렬·무관 행동·저장/로드·예측 검증, 장면 구경꾼·벽을 구현했다(d6ed530, ADR-600). 자동 검증 완료이며 직접 플레이는 사용자 확인 대기이다.
- **M4 1단계 시작 방·능력 선택**: 2026-12-09 사용자 승인("권장안대로 진행") 후 Bootstrap이 정식 정의(`MainScenarioContent`, ContentVersion 2)로 시작해 Editor 생성 장면 `StartRoom`을 연다. 07:00에 시간이 멈춘 채 방의 물건 9개 중 하나를 E로 고르며, 이 빌드에서는 AB_009(연필꽂이·염력)만 고를 수 있고 나머지 8개는 "미구현" 표시만 한다. 선택 물건 101~109에 임시 질량을 선언했고 UI는 UI Toolkit이다(8f77c1a, ADR-601). 자동 검증 완료이며 직접 플레이와 한글 글꼴 표시는 사용자 확인 대기이다.
- **M4 2단계 플레이어 위치·자세 저장**: 2026-12-09 사용자 승인("구현해") 후 실제 위치·몸 yaw·시선 pitch·motor 속도를 세계에 기록하고 F5의 현재 프레임 checkpoint/F8 복원, 회차 초기화·이전 binding/실행 세대 거부·예측 격리를 구현했다(8f77c1a, ADR-602). 세계 v9/세션 v2, Main·M1·CausalChainPlay 정의 콘텐츠 v3이다. EditMode 608/608·PlayMode 82/82·headless 373/373. 직접 플레이는 확인 대기이다.
- **M4 3단계 두 지역 Streaming**: 2026-12-09 사용자 승인("권장 범위와 저장 정책으로 구현") 후 시작 방↔테스트 골목 도보 이동·Additive 환경 로드/해제·지속 rig/UI, 물건 pose/속도·운반/염력 보존, 실패 재시도·취소/이전 콜백 차단을 구현했다(8f77c1a, ADR-603). 세계 v10/세션 v2·Main 콘텐츠 v4. EditMode 647/647·PlayMode 90/90·headless 411/411. 직접 플레이는 대기이다.
- **M4 4단계 HUD·노트**: UI Toolkit HUD(시각·회차·능력·조준 안내), J 노트(현재 회차 정보·이전 회차 기억·개인 메모), Session 메모 단일 writer, 노트 동안 논리 시간·물리(simulationMode Script)·게임 입력 정지, 세션 v3를 구현했다(8f77c1a, ADR-604). 세계 v10·콘텐츠 버전 유지. EditMode 691/691·PlayMode 98/98(PastFuture 96 + Input System 2)·headless 454/454. 사용자 승인 확인("네, 승인했어요"). 직접 플레이는 대기이다.
- **M4 5~7단계 조사·생활·테스트 엔딩**: [테스트 미스터리](ADR/ADR-605.md)(2fc3521), [근무와 구매](ADR/ADR-606.md)(069e352), [테스트 사고와 Day 3 생활](ADR/ADR-607.md)(c574af1)까지 자동 검증을 마쳤다. 당시 저장은 세계 v13·세션 v5·Main v7이었다. 현행은 ADR-617의 세계 v20·세션 v6·Main v14·simulation module v2·file format v1이며 이전 세계 v1~v19·세션 v1~v5는 변환 없이 거부한다. 단계별 근거는 4.3·4.4절에 있다.
- **M4 8단계 통합 검증**: [ADR-608](ADR/ADR-608.md)의 두 회차 흐름과 복구 경로를 자동 검증했다. 테스트 커밋은 `1a2ac28`이다. 2026-12-14 사용자 직접 플레이 피드백 “점프가 안되네 근데 만족스러워”를 [기록표](M4Playtest.md)에 남겼다. 전반적인 만족은 확인했으며, 자발적 재시도·반복 의향과 생존 이후 목표는 추가 확인 대기이다. 점프는 ADR-572에서 구현하지 않은 기능이며 개선 후보로 남긴다.
- **M5 1단계 예측 정보 경계**: 2026-12-14 M5 방향과 [ADR-609](ADR/ADR-609.md) 상세 범위 제시 후 사용자 “그다음 진행해”로 승인받아 구현했다(3bbc18f). 같은 sandbox 실행에서 주인공의 새 직접 관찰·본인 사망만 불변 단편으로 반환하며 실제 지식에는 편입하지 않는다. EditMode 791/791·PlayMode 105/105·headless 557/557, 격리 결함 주입 headless 11종·Unity 3종 검출 후 복원. 저장 버전 유지, 실제 AB_007 발동·초기 효과·UI는 후속이며 M1~M4 종료를 뜻하지 않는다.
- **M5 2단계 AB_007 실제 사용**: 2026-12-15 사용자 요청과 이전 저장 미지원 정책 승인 후 종이 E 선택·자동 초기 예지·F 직접 사용 Command/이력·읽기 전용 UI·F8/F9 수명 격리를 구현했다(3bbc18f, [ADR-610](ADR/ADR-610.md)). 전체 EditMode 818/818·PlayMode 109/109·headless 583/583 통과. 격리 결함 주입 headless 11종·Unity 3종 검출 후 복원했다. 이 단계는 세계 v14·Main v8이며 별도 예지 노트·저장/계승은 ADR-611에서 이어 구현한다. 실제 지식으로는 편입하지 않는다. 직접 조작감·한글/IME·Windows는 NotRun이다.

- **M5 3단계 예지 노트·저장·계승**: 2026-12-16 사용자 요청과 세션 v6·이전 세션 v1~v5 미지원 승인을 받아 구현했다(3bbc18f, [ADR-611](ADR/ADR-611.md)). J 예지 기록·메모/가설 출처 참조·F5/F8·전환 A/C·회차 계승을 연결했다. 실제 지식과 분리된 예측/미검증 기록을 유지한다. 전체 EditMode 871/871·PlayMode 111/111·headless 635/635 통과, 격리 결함 11종·UI 3종 검출 후 복원했다. 직접 조작감·한글/IME·Windows는 NotRun이다.

- **M5 4단계 AB_008 바람 조작**: 2026-12-16 사용자 “그다음 AB_008 구현 진행해” 요청으로 선풍기 선택·초기 바람·F 돌풍, 실제 질량/범위/가림막과 물리·목격/구조 credit, HUD·F5/F8·회차 초기화를 구현했다(3bbc18f, [ADR-612](ADR/ADR-612.md)). 전체 EditMode 924/924·PlayMode 120/120·headless 687/687 통과, 격리 결함 12종·입력/물리 5종 검출 후 복원했다. 실제 조작감·한글/IME·Windows는 NotRun이다. 당시 세계 v15·Main v9, 세션 v6이며 이전 세계 v1~v14는 미지원이다.

- **M5 5단계 AB_001 시간 조작**: 2026-12-16 사용자가 범위(물체 하나 정지, 정지 중 힘 무시, 이전 저장 미지원)를 고른 뒤 구현했다(3bbc18f, [ADR-613](ADR/ADR-613.md)). 시계 선택·첫 효과·F 정지/해제·만료·줍기·목격·HUD·F5/F8·회차 초기화를 연결했다. 전체 EditMode 976/976·PlayMode 131/131·headless 738/738 통과, 결함 주입 17종·7종 검출 후 복원했다. 실제 조작감·한글/IME·Windows는 NotRun이다. 당시 세계 v16·Main v10, 세션 v6이며 이전 세계 v1~v15는 미지원이다.

- **M5 6단계 AB_002 투시**: 2026-12-16 사용자가 범위(윤곽 + 실제 목격, 이전 저장 미지원)를 고른 뒤 구현했다(36fbb4a, [ADR-614](ADR/ADR-614.md)). 안경 선택·첫 효과·F 켜기/끄기·만료·거리/두께·벽 너머 윤곽·목격·HUD·F5/F8·회차 초기화를 연결했다. 전체 EditMode 1008/1008·PlayMode 135/135·headless 769/769 통과, 결함 주입 17종·8종 검출 후 복원했다. 실제 조작감·한글/IME·Player 빌드·Windows는 NotRun이다. 당시 세계 v17·Main v11, 세션 v6이었다.
- **M5 7단계 AB_004 기억 탐색**: 2026-12-17 사용자가 범위(동의 없이 가능, 최근 겪은 일 1개, 이전 저장 미지원)를 고른 뒤 구현했다(146d308, [ADR-615](ADR/ADR-615.md)). 책 선택·첫 기억·2 m 안의 NPC에게 F·노트의 “타인의 기억” 구분·F5/F8·회차 계승을 연결했다. 전체 EditMode 1040/1040·PlayMode 136/136·headless 800/800 통과, 결함 주입 19종·6종 검출 후 복원했다. 실제 조작감·한글/IME·Windows는 NotRun이다. 당시 세계 v18·Main v12, 세션 v6이었다.
- **M5 8단계 AB_003 과거 관찰**: 2026-12-17 사용자가 범위(이번 회차 그 자리의 일 1개, 잔상 + 노트, 이전 저장 미지원)를 고른 뒤 구현했다(b3afeb7, [ADR-616](ADR/ADR-616.md)). 거울 선택·첫 잔상·3 m 안의 과거를 F로 보기·빛바랜 형상·노트의 “과거의 잔상” 구분·F5/F8·회차 계승을 연결했다. 전체 EditMode 1069/1069·PlayMode 138/138·headless 828/828 통과, 결함 주입 19종·9종 검출 후 복원했다. 실제 조작감·한글/IME·Player 빌드·Windows는 NotRun이다. 당시 세계 v19·Main v13, 세션 v6이었다.
- **M5 9단계 AB_006 투명화**: 2026-12-17 사용자가 범위(혼자일 때의 행동 관찰, 움직이면 발소리로 들킴, 이전 저장 미지원)를 고른 뒤 구현했다(c1227b5, [ADR-617](ADR/ADR-617.md)). 커튼 선택·첫 투명화·F로 켜고 끄기·발소리·충돌 유지·혼자일 때의 행동 목격·화면 테두리·F5/F8·회차 계승을 연결했다. 전체 EditMode 1103/1103·PlayMode 140/140·headless 861/861 통과, 결함 주입 23종·8종 검출 후 복원했다. 실제 조작감·한글/IME·Player 빌드·Windows는 NotRun이다. 당시 세계 v20·Main v14, 세션 v6이었다.
- **M5 10단계 AB_005 전자기기 제어**: 2026-12-17 사용자가 범위(조명 + CCTV 기록, 손으로 내리는 차단기 포함, 이전 저장 미지원)를 고른 뒤 구현했다(a27284d, [ADR-618](ADR/ADR-618.md)). 모니터 선택·조명 깜박임·F로 조명 전환과 CCTV 읽기·E로 차단기 조작·정전 중 미기록·노트의 “CCTV 기록” 구분·F5/F8·회차 계승을 연결했다. 시작 방의 9개 능력을 모두 고를 수 있다. 전체 EditMode 1157/1157·PlayMode 142/142·headless 910/910 통과, 결함 주입 28종·10종 검출 후 복원했다. 실제 조작감·한글/IME·Player 빌드·Windows는 NotRun이다. 당시 세계 v21·Main v15, 세션 v6이었다.
- **M5 11단계 자료 제출과 입증**: 2026-12-17 사용자가 범위(자료 제출과 입증, 서로 다른 출처 2개, 이전 저장 미지원)를 고른 뒤 구현했다(d48d4c2, [ADR-619](ADR/ADR-619.md)). 골목의 테스트 조사원에게 E로 실제 자료 제출·들은 증언 알리기·판단 묻기, 점원의 기록장, 노트의 제출·판단 표시, F5/F8·회차 초기화를 연결했다. 능력 없이 입증되지만, 당시에는 쪽지와 기록장이 모두 필요했다. 전체 EditMode 1201/1201·PlayMode 144/144·headless 953/953 통과, 결함 주입 31종·11종 검출 후 복원했다. 실제 조작감·한글/IME·Player 빌드·Windows는 NotRun이다. 당시 세계 v22·Main v16, 세션 v6이었다.
- **M5 12단계 대체 자료**: 2026-12-17 사용자가 대체 경로(세 번째 자료 추가)와 이전 저장 미지원을 고른 뒤 구현했다(6b939b6, [ADR-620](ADR/ADR-620.md)). 골목 북쪽 벤치의 테스트 행인의 메모를 더해, 쪽지·기록장·메모 중 하나를 놓쳐도 나머지 둘로 입증할 수 있다. 전체 EditMode 1213/1213·PlayMode 145/145·headless 965/965 통과, 결함 주입 13종·3종 검출 후 복원했다. 실제 조작감·한글/IME·Player 빌드·Windows는 NotRun이다. 당시 세계 v22·Main v17, 세션 v6이었다.
- **M5 13단계 추리 보드**: 2026-12-17 사용자가 “추리 보드 UI”를 고른 뒤 구현했다(5831bc3, [ADR-621](ADR/ADR-621.md)). J 노트에서 아는 정보를 4개까지 나란히 놓고 출처·얻은 방법·때를 비교하고, 그 카드로 가설을 만들거나 만든 가설을 다시 펼친다. 정답이나 모순은 알려 주지 않는다. 전체 EditMode 1227/1227·PlayMode 146/146·headless 979/979 통과, 결함 주입 20종·11종 검출 후 복원했다. 저장 형식과 콘텐츠 버전은 그대로다. 실제 조작감·한글/IME·Player 빌드·Windows는 NotRun이다.
- **M5 14단계 점프**: 2026-12-17 사용자가 “점프”를 고른 뒤 구현했다(7a17ba6, [ADR-622](ADR/ADR-622.md)). Space로 땅에서 한 번 0.55 m를 뛴다. 노트·능력 선택·재시작 확인 중에는 뛰지 않고, 공중 저장은 불러온 뒤 이어진다. 전체 EditMode 1233/1233·PlayMode 165/165·headless 979/979 통과, 결함 주입 18종 중 17종 검출 후 복원했다. 저장 형식과 콘텐츠 버전은 그대로다. 실제 조작감·Player 빌드·Windows는 NotRun이다.
- **M5 15단계 CCTV 기록 카드**: 2026-12-21 사용자가 범위안의 추천안을 고른 뒤 구현했다(da81f1a, [ADR-623](ADR/ADR-623.md)). 골목의 빈 카드를 들고 녹화기에 E로 최신 CCTV 기록을 복사하고, R로 읽고, 조사원에게 제출한다. CCTV를 출처 1개로 세므로 자료 둘을 놓쳐도 남은 하나와 카드로 입증할 수 있다. 능력은 필요 없다. 전체 EditMode 1288/1288·PlayMode 167/167·headless 1033/1033 통과, 결함 주입 28종·4종 검출 후 복원했다. 실제 조작감·한글/IME·Player 빌드·Windows는 NotRun이다. 당시 세계 v23·Main v18, 세션 v6이었다.
- **M5 16단계 전해 들은 증언**: 2026-12-21 사용자가 범위안을 승인한 뒤 구현했다(2c93c20, [ADR-624](ADR/ADR-624.md)). 주민은 Day 1 12:00부터 대답하지 않고, 07:33에 같은 말을 들은 테스트 행인이 E로 옮겨 준다. 조사원은 이를 비교할 증언으로 받지만 자료 출처로 세지 않는다. 화면에는 전해 들은 말이라고 표시한다. 전체 EditMode 1319/1319·PlayMode 168/168·headless 1063/1063 통과, 결함 주입 27종·2종 검출 후 복원했다. 실제 조작감·한글/IME·Player 빌드·Windows는 NotRun이다. 현재 세계 v24·Main v19, 세션 v6이며 이전 저장은 미지원이다.
- **M5 17단계 9개 능력 공통 계약·일반 조사 경로**: 2026-12-22 사용자가 권장안(“권장안대로 진행”)을 승인한 뒤 검사를 더했다(7ba9dde, [ADR-625](ADR/ADR-625.md)). 9개 능력 모두 같은 틀로 선택·초기 효과 1회·다른 능력 거부(9×8)·선택 전 거부·1회 사용 기록·저장/불러오기·다음 회차 초기화를 확인하고, 9개 선택 각각에서 능력을 쓰지 않고 증언·전해 들은 말·CCTV 카드의 세 경로로 입증한다. cost·cooldown·interrupt는 원문에 공통 정의가 없어 Blocked다. 게임 코드·저장 형식은 바꾸지 않았고 제품 결함은 나오지 않았다. 전체 EditMode 1448/1448·PlayMode 170/170·headless 1192/1192 통과, 결함 주입 headless 7종·PlayMode 1종 검출 후 복원했다. 직접 플레이는 NotRun이다.
- **M5 종료 판단**: 2026-12-22 사용자 “M5 종료 기록 진행”으로 [ADR-626](ADR/ADR-626.md)을 기록했다. Handover M5 완료 기준(능력별 계약, 일반 조사 경로, 증거/주장/입증 구분)은 원문이 허용하는 범위에서 자동 검증을 마쳤다. 직접 플레이 확인표 11개가 모두 NotRun이고 QG_007도 판단 보류라 M5 종료는 보류한다. 정식 E_001~035·M_001~007과 능력 공통 cost·cooldown·interrupt는 원문 상세가 없어 범위 밖(M7 또는 새 ADR)이다. 코드·저장 형식 변경과 테스트 실행은 없다.
- **M6 1단계 9개 구역·위치 조회**: 2026-12-22 사용자가 M6 단계안과 1단계 범위(“그 범위로 1단계 구현해”)를 승인한 뒤 구현했다(e863a70, [ADR-627](ADR/ADR-627.md)). GDD 7.3의 9구역을 정의로 올리고(`District.01`~`09`는 잠정 형식), 02 주거지역에만 시작 방·골목 Site를 두었다. 나머지 8개는 이름뿐이다. `LocationRef`는 정의와 세계 위치에서 계산하며 저장하지 않는다. Main 정의는 모든 시작 위치·NPC 일과 목적지가 Site 안이어야 한다. 저장·콘텐츠 버전은 그대로다(세계 v24·세션 v6·Main v19). 결과 수치는 4.5절에 있다.
- **M6 2단계 항구 연결·걷는 경로**: 2026-12-22 사용자가 권장안(“권장안대로 구현해”)을 승인한 뒤 구현했다(92f0cce, [ADR-628](ADR/ADR-628.md)). 골목 남쪽 벽에 폭 2 m 문을 내고 05 항구의 테스트 길(60 m)과 광장(20 × 20 m)을 greybox로 더했다. Site 사이 portal과 최단 걷는 경로(거리 ÷ 속도 × 배율), 3번째 streaming 지역, 문마다 장벽을 구현했다. 실제 키로 걸은 시간은 예상과 1% 안에서 맞았다(골목→광장 65.2 m, 현실 21.8초·게임 436초). 테스트 주민이 문 바로 앞에 서 있어 곧게 걸으면 막히는 문제를 찾았고, 콘텐츠는 바꾸지 않고 보고했다. 전체 EditMode 1464/1464·PlayMode 174/174·headless 1208/1208, 결함 주입 headless 10종·PlayMode 1종 검출. 저장 버전 변경 없음. [직접 확인표](M6HarborPlaytest.md)는 NotRun이다.
- **M6 3단계 시설**: 2026-12-22 사용자가 범위안(“이 범위로 구현해”)을 승인한 뒤 구현했다(33e00ac, [ADR-629](ADR/ADR-629.md)). 시설의 영업·잠금·문을 따로 저장하고 출입 허가는 계산한다. 영업은 예정 사건으로 정확한 시각에, 잠금은 관리인이 실제로 문 앞에 섰을 때 방문당 한 번 바뀐다. 광장 동쪽에 테스트 창고(08:00~19:00)와 창고지기(07:50 열고 19:05 잠금)를 greybox로 더했고, 플레이어는 문에 E를 쓴다(바깥에서 잠기면 실패, 안에서는 풀 수 있음). 안에서 푼 문을 관리인이 곧바로 다시 잠그는 결함을 검사에서 찾아 고쳤다. 전체 EditMode 1476/1476·PlayMode 175/175·headless 1219/1219, 결함 주입 headless 12종 중 11종·PlayMode 1종 검출(관리인 사망 검사는 NPC 일과가 이미 막아 중복 방어). 세계 v25·Main v20, 세션 v6 그대로. [직접 확인표](M6FacilityPlaytest.md)는 NotRun이다.
- **M6 4단계 NPC 경로·생활·LOD**: 2026-12-23 사용자가 범위안(“이 범위로 구현해”)을 승인한 뒤 구현했다(6edcccd, [ADR-630](ADR/ADR-630.md)). NPC 걸음이 Site portal을 모서리로 지나고(위치는 시각에서 계산), 테스트 창고지기의 일과를 생활 정의(`NpcWorkLife`)에서 만들며 집을 골목으로 옮겨 처음으로 지역을 오가는 NPC가 되었다(07:28 출발, 약 89 m·22분). NPC LOD는 SLOD0(active 지역, 몸 있음)·SLOD2(논리만) 두 단계를 계산만 하고, 몸은 SLOD0인 동안에만 있다. 플레이어가 방에 있든 항구에 있든 같은 하루의 NPC·창고 결과가 같음을 검사했다. 기존 골목 NPC가 화면에서 2.1~5.5 m/s로 걸어 1.4 m/s 검사를 통과하지 못해, 생성 속도(1.4)와 검사 상한(6)을 나눴다(기존 NPC는 바꾸지 않음). 모서리를 저장해야 해서 세계 v26이 되었다(범위안은 v25 유지 예정). 전체 EditMode 1484/1484·PlayMode 176/176·headless 1226/1226, 결함 주입 headless 12종·PlayMode 1종 검출. 세계 v26·Main v21, 세션 v6 그대로. [직접 확인표](M6NpcCommutePlaytest.md)는 NotRun이다.
- **M6 5단계 원장·고용**: 2026-12-23 사용자가 범위안(“이 범위로 구현해”)을 승인한 뒤 구현했다(2e50cdb, [ADR-631](ADR/ADR-631.md)). 돈은 계좌(Id·소유자·보통/외부)에만 있고 posting 합이 0인 거래로만 움직이며, 모든 거래에 멱등 키가 있다(같은 이동의 재시도는 변화 없음, 다른 이동은 `LedgerKeyConflict`). 테스트 상점의 근무·구매는 금액·조건 그대로 새 원장으로 옮겼다. 테스트 창고지기를 창고 사업 계좌(30,000원)에서 일당 8,000원으로 고용해, 근무 자리에서 실제로 일한 구간을 기록하고 근무일 20:00에 의무를 만들어 낼 수 있는 동안 갚는다(정상이면 Day 4부터 미지급). 늦음·사망·저장·위조·새 회차·예지를 검사했다. 전체 EditMode 1492/1492·PlayMode 176/176(1회차 175/176은 기존 `T_016`의 걷는 경로에 따른 간헐 실패, 재실행 통과)·headless 1233/1233, 결함 주입 headless 12종 중 11종·PlayMode 1종 검출(미검출 1종은 중복 방어라 결과가 같음). 세계 v27·Main v22, 세션 v6 그대로. [직접 확인표](M6PayrollPlaytest.md)는 NotRun이다.
- **M6 6단계 무단 침입·신고·출동**: 2026-12-23 사용자가 범위안(“이 범위로 구현해”)을 승인한 뒤 구현했다(ae37eb5, [ADR-632](ADR/ADR-632.md)). 영업 시간 밖에 주인공이 창고 안에 있으면 아무도 보지 않아도 실제 범죄로 기록한다. 창고지기가 창고 안에서 보면(6 m 안이면 주인공, 멀면 “누군가”) 테스트 순경 900602에게 전화(10분 지연 메시지)로 신고하고, 순경은 신고를 읽어 사건(신고된 장소·용의자·마지막 위치)을 연다. 근무 중이면 도시 경로로 창고 문 앞까지 걸어가 5분 둘러보고 돌아와 원래 근무를 잇는다. 현장에서 본 사람은 기록하지만 용의자로 만들지 않고, 체포·구금·벌금은 없다(7단계로 분리). 순경 사망·근무 외 시각·저장·위조·새 회차·예지를 검사했다. 전체 EditMode 1503/1503·PlayMode 177/177·headless 1243/1243, 결함 주입 headless 12/12종·PlayMode 1종 검출. 세계 v28·Main v23, 세션 v6 그대로. [직접 확인표](M6CrimePlaytest.md)는 NotRun이다.
- **M6 7단계 체포·구금·벌금**: 2026-12-23 사용자가 범위안(“이 범위로 구현해”)을 승인한 뒤 구현했다(커밋 `dc52204`, [ADR-633](ADR/ADR-633.md)). 순경이 둘러보는 중 신고가 이름 지은 주인공을 직접 보면 본 자리 1 m 앞까지 걸어가고, 도착했을 때 2 m 안에 있으면 체포한다(추격 없음). 같은 change에서 벌금 5,000원을 지갑에서 원장으로 받거나(모자라면 미납 기록), 구금 기록을 남기고, 주인공을 광장 서쪽 테스트 유치실로 옮긴다(세계가 플레이어를 옮기는 `PlayerPoseOperations.Relocate`, rig가 따름). 구금 중 문 조작은 `InCustody`로 거부, 유치실 문은 닫히고 2시간 뒤 석방되면 열린다. 회차는 끝나지 않고 새 회차는 구금 없이 시작한다. EditMode 1514/1514·PlayMode 178/178·headless 1253/1253, 결함 주입 headless 12종·PlayMode 1종 모두 검출. 세계 v29·Main v24, 세션 v6 그대로. [직접 확인표](M6CustodyPlaytest.md)는 NotRun이다.
- **M6 8단계 버스 1노선**: 2026-12-23 사용자가 범위안(“이 범위로 구현해”)을 승인한 뒤 구현했다(커밋 `b34a5a1`, [ADR-634](ADR/ADR-634.md)). 05 항구 광장 남쪽과 01 중심 시가지 테스트 정류장 사이 300 m를 버스 한 대가 30분 간격으로 오간다(Day 1~7 07:30~21:00, 현실 36초·게임 12분). 보도로 걸어갈 수도 있다. 정차 중 문 앞 E로 타면 요금 500원·탑승 기록·좌석 이동이 한 change로 일어나고, 도착 시각에 정류장에 선다. 버스 위치는 게임 시각에서 계산한다. 도착지 Region은 탑승 때부터 불러온다. EditMode 1530/1530·PlayMode 182/182(4묶음 합)·headless 1268/1268, 결함 주입 headless 14/15종(1종은 중복 방어)·PlayMode 3종 검출. 세계 v30·Main v25, 세션 v6 그대로. [직접 확인표](M6BusPlaytest.md)는 NotRun이다. 도중에 M1부터 있던 `PlayerMotor` 튕김 결함을 찾았고 고치지 않았다(ADR-634).
- **M6 9단계 부하 측정·통합 검증**: 2026-12-23 사용자가 범위안(“이 범위로 구현해”)을 승인한 뒤 진행했다(커밋 `1b258a1`, [ADR-636](ADR/ADR-636.md)). 검사와 측정 도구만 더했고 게임 코드·콘텐츠·저장 버전은 그대로다. 한 회차에 근무·구매·침입·체포·버스·급여를 이은 통합 검사 5개가 통과했다. 논리 처리는 급여 받는 NPC 1,000명까지 4 ms 후보 안(p99 2.7 ms)이고 5,000명은 넘는다(급여 확인이 원인, 미수정). Mac Development Player 1080p에서는 모든 구간의 가장 긴 프레임이 8.3 ms였다. Windows는 NotRun이다.

## 1. 확인된 개발 환경 (2026-11-24~25 실측)

| 항목 | 값 |
|---|---|
| 장비 | MacBook Air (Mac16,12), Apple M4 10코어(P4+E6), RAM 16GB, macOS 26.3.1 |
| 저장 공간 | 내장 SSD 228GB, 남은 공간 약 31GB (2026-11-25 23:30, .NET SDK·VS Code·Windows 모듈 설치 후), 외장 SSD 없음 |
| Unity | Hub 4.0.1, Editor 6000.3.29f1 (revision 96d2fe17529c, arm64), 라이선스 활성 상태로 실행됨 |
| Unity 모듈 | Mac Standalone(Mono), Windows Build Support (Mono) (2026-11-25 설치, 978MB). Windows IL2CPP는 Mac용 모듈 목록에 없음 |
| 템플릿 | Universal 3D (`com.unity.template.3d-cross-platform` 17.0.14), URP 17.3.0 |
| 프로젝트 설정 | Force Text, Visible Meta Files, Input System only, Linear, API .NET Standard 2.1 |
| Git | 2.50.1 (Apple), Git LFS 3.8.1 (Homebrew) |
| 원격 | GitHub private `TirTir/PastFuture`, 브랜치 `main` |
| IDE | Visual Studio Code 1.147.0 (Homebrew cask), 확장 Unity `visualstudiotoolsforunity.vstuc` 1.3.2, C# Dev Kit 3.40.215, C# 2.160.4. Unity External Script Editor = VS Code (2026-11-25 사용자 선택) |
| .NET SDK | 10.0.404 (LTS, 사용자 선택)와 11.0.100 (Homebrew `dotnet-sdk@10`이 `dotnet-sdk`에 의존해 함께 설치). 기본 `dotnet`은 11.0.100. Unity 컴파일에는 쓰이지 않음 |
| Windows 검증 장비 | 없음 (2026-11-26 사용자 답). 실제 Windows 실행은 장비 확보 때까지 이월 |

## 2. M0 완료 기준 (Handover 4절)

| 기준 | 상태 | 근거 |
|---|---|---|
| Mac 사양, disk, Unity patch 확인 | 완료 | 1절 실측 |
| URP 프로젝트 실제 실행 | 완료 | `/Users/yujin/Projects/PastFuture`에서 Editor 실행, Editor.log 컴파일 오류 0건 |
| private Git + LFS, 첫 commit/clone | 완료 | 커밋 1237ee3 push, 새 clone에서 HEAD·파일 63개·LFS 파일 sha256 일치 |
| asmdef, Domain UnityEngine 분리 | 완료 | 커밋 af4dd26, ADR-563/568 |
| EditMode smoke | 완료 | 2026-11-25 batchmode EditMode 5/5 Passed, exit 0 (커밋 af4dd26). 최근 실행 14/14 Passed (3절) |
| 순수 C# smoke | 완료 | 커밋 a450feb, ADR-570. `Tools/Headless`에서 Domain/Application 소스를 Unity 없이 `netstandard2.1`로 빌드, `dotnet test` 2/2 Passed (SDK 10.0.404), 음성 확인(UnityEngine 사용 시 빌드 실패) |
| docs | 완료 | 커밋 5458754: Handover.md 원본 사본, 이 문서, DevelopmentRules.md, ADR/, CLAUDE.md, README.md |
| 최소 씬, Manual DI (Handover 4.1-3) | 완료 | 커밋 a73aa29, ADR-569. Bootstrap 씬(Build 0번), `GameBootstrapper`, `CompositionRoot`, `LifetimeScope`. EditMode 14/14 Passed, Editor 수동 Play/Stop 2회 로그 확인. UNITY_T003/T008은 2026-11-26 M1 PlayMode 테스트에서 Passed (4절) |
| Windows 경로 확인 | Mac 범위 완료, 실제 실행 이월 | 커밋 7646731, ADR-571. Mac에서 Windows Mono Development Build 성공 (프로젝트 사본, exit 0, errors 0, PE32+ x86-64). 2026-11-26 원래 프로젝트 Editor에서 `PastFuture.Editor.dll` 재컴파일 성공 (`BuildWindows.cs` 포함, CS 오류·경고 0건). 실제 Windows 실행(UNITY_T049)은 Windows 장비가 없어 NotRun, 장비 확보 때까지 이월 (2026-11-26 사용자 결정) |

## 3. 테스트 실행 기록

2026-12-23 M6 9단계(ADR-636)는 **headless 1273/1273·EditMode 1542/1542·PlayMode 186/186(3묶음 합)** 통과했다. PlayMode 첫 실행에서 `SaveLoadPlayModeTests.F5ThenF8_LoadsTheSavedLoop…`가 1회 실패했고, 묶음 재실행 148/148과 단독 80회 반복은 모두 통과했다(원인 미확인, ADR-636). 필터 없는 실행에는 Explicit 측정 5개가 Skipped로 더 나온다. 통합 검사 결함 주입 12/12종 검출. 측정값은 ADR-636 표에 있다.

2026-12-23 `PlayerMotor` 튕김 수정(ADR-635)은 **EditMode 1537/1537·PlayMode 186/186(3묶음 합)·headless 1268/1268** 통과했다. failed/skipped/inconclusive 0·C# 경고/오류 0이다. 블록 반복 걷기 검사는 수정 전 26회 중 16회·10회 튕겨 실패했고 수정 후 0회다. 첫 수정이 만든 회귀(원점에서 먼 곳의 걷기)와 근거는 [ADR-635](ADR/ADR-635.md)에 있다. 새 검사는 Handover ID 없음. 커밋 1bddece.

2026-12-21 M5 16단계는 **EditMode 1319/1319·PlayMode 168/168·headless 1063/1063** 통과했다. failed/skipped 0·C# 경고/오류 0이다. PlayMode는 두 부분으로 나눠 실행했다. 도중의 실패와 근거는 [ADR-624](ADR/ADR-624.md)에 있다.

2026-12-22 M5 17단계는 **EditMode 1448/1448·PlayMode 170/170·headless 1192/1192** 통과했다. failed/skipped/inconclusive 0·C# 경고/오류 0이다. Editor를 닫고 원본에서 실행했다. 도중의 실패(종이 첫 예지 처리, Unity NUnit의 `SetName`, Esc 뒤 커서 다시 잡기)와 결함 주입 근거는 [ADR-625](ADR/ADR-625.md)에 있다.

2026-12-21 M5 15단계는 **EditMode 1288/1288·PlayMode 167/167·headless 1033/1033** 통과했다. failed/skipped 0·C# 경고/오류 0이다. PlayMode는 두 부분으로 나눠 실행했다. 첫 전체 실행의 실패 1건(기존 개수 기대값)과 근거는 [ADR-623](ADR/ADR-623.md)에 있다.

2026-12-18 M5 14단계는 **EditMode 1233/1233·PlayMode 165/165·headless 979/979** 통과했다. failed/skipped 0·C# 경고/오류 0이다. 첫 구현이 전체 검사를 통과한 뒤 찾은 모서리 버그와 근거는 [ADR-622](ADR/ADR-622.md)에 있다.

2026-12-17 M5 13단계는 **EditMode 1227/1227·PlayMode 146/146·headless 979/979** 통과했다. failed/skipped 0·C# 경고/오류 0이다. 첫 headless·PlayMode 실행의 실패 각 1개(새 검사의 기대값)와 근거는 [ADR-621](ADR/ADR-621.md)에 있다.

2026-12-17 M5 11단계는 **EditMode 1201/1201·PlayMode 144/144·headless 953/953** 통과했다. failed/skipped 0·C# 경고/오류 0이다. 첫 PlayMode 실행의 실패 1개(개수 기대값)와 근거는 [ADR-619](ADR/ADR-619.md)에 있다.

2026-12-17 M5 12단계는 **EditMode 1213/1213·PlayMode 145/145·headless 965/965** 통과했다. failed/skipped 0·C# 경고/오류 0이다. 첫 PlayMode 실행의 실패 1개(새 검사의 기대값)와 근거는 [ADR-620](ADR/ADR-620.md)에 있다.

2026-12-17 M5 10단계는 **EditMode 1157/1157·PlayMode 142/142(프로젝트 140 + Input System 2)·headless 910/910** 통과했다. failed/skipped 0·C# 경고/오류 0이다. 첫 PlayMode 실행의 실패 4개(개수 기대값)와 근거는 [ADR-618](ADR/ADR-618.md)에 있다.

2026-12-17 M5 9단계는 **EditMode 1103/1103·PlayMode 140/140(프로젝트 138 + Input System 2)·headless 861/861** 통과했다. failed/skipped 0·C# 경고/오류 0이다. 근거는 [ADR-617](ADR/ADR-617.md)에 있다.

2026-12-17 M5 8단계는 **EditMode 1069/1069·PlayMode 138/138(프로젝트 136 + Input System 2)·headless 828/828** 통과했다. failed/skipped 0·C# 경고/오류 0이다. UNITY_T029는 렌더링 결과의 픽셀까지 확인한다. 첫 전체 실행의 실패와 원인은 [ADR-616](ADR/ADR-616.md)에 있다.

2026-12-17 M5 7단계는 **EditMode 1040/1040·PlayMode 136/136(프로젝트 134 + Input System 2)·headless 800/800** 통과했다. failed/skipped 0·C# 경고/오류 0이다. 중간 PlayMode 전체 실행에서 기존 `F8_PutsAnItemAtItsSavedRestingPlace…`가 한 번 간헐 실패했다(ADR-605에도 기록). 자세한 근거는 [ADR-615](ADR/ADR-615.md)에 있다.

2026-12-16 M5 6단계는 **EditMode 1008/1008·PlayMode 135/135(프로젝트 133 + Input System 2)·headless 769/769** 통과했다. 모두 exit 0·failed/skipped/inconclusive 0·C# 경고/오류 0이다. UNITY_T028은 렌더링 결과의 픽셀까지 확인한다. 자세한 근거는 [ADR-614](ADR/ADR-614.md)에 있다.

2026-12-16 M5 5단계는 **EditMode 976/976·PlayMode 131/131(프로젝트 129 + Input System 2)·headless 738/738** 통과했다. 최종 실행은 모두 exit 0·failed/skipped/inconclusive 0·C# 경고/오류 0이다. PlayMode 첫 전체 실행은 130/131이었다. 기존 `F5ThenF8_LoadsTheSavedLoop_AndTheRoomShowsItsHeldBox`가 다른 빌드와 동시에 돌 때 실패했고, 단독 실행과 부하 없는 전체 재실행은 통과했다. 원인은 30프레임 대기 초과로 추정하며 확정하지 않았다. 자세한 근거는 [ADR-613](ADR/ADR-613.md)에 있다.

2026-12-16 M5 4단계는 기준 EditMode 871/871·headless 635/635에서 **EditMode 924/924·PlayMode 120/120(프로젝트 118 + Input System 2)·headless 687/687** 통과했다. 모두 exit 0·failed/skipped/inconclusive 0·최종 C# 오류/경고 0이다. 새 공유 52개·실제 물리 7개·시작 방 입력 2개·이전 세계 v14 거부 1개를 추가했다. 격리 결함 12종·Unity 입력/물리 5종 검출과 복원 52/52·17/17 및 소스 diff 일치를 확인했다. 테스트 버전 기대/참조 컴파일 수정과 물리 세기/scene 주입 근거는 [ADR-612](ADR/ADR-612.md), 사람 체감/한글 IME/Windows NotRun은 [바람 직접 확인표](M5AerokinesisPlaytest.md)에 남겼다.

2026-12-16 M5 3단계는 기준 EditMode 818/818·headless 583/583에서 새 공유 52개·실제 UI 2개·이전 세션 거부 1개를 추가해 **EditMode 871/871·PlayMode 111/111(프로젝트 109 + Input System 2)·headless 635/635** 통과했다. 모두 exit 0·failed/skipped/inconclusive 0·C# 경고/오류 0이다. 격리 결함 주입 headless 11종·Unity UI 3종을 검출하고 52/52·8/8 복원 및 소스 diff 일치를 확인했다. 초기 session module 필드 누락·테스트 fixture/컴파일 수정·callback 공백 보강·격리 incremental build 정리는 [ADR-611](ADR/ADR-611.md)에 남겼다. 원본 Editor를 유지했고 사람 조작감·한글/IME·Windows는 [직접 확인표](M5PrecognitionPlaytest.md)의 NotRun이다.

2026-12-15 M5 2단계는 기준 EditMode 791/791·headless 557/557, 변경 후 전체 EditMode 818/818·PlayMode 109/109(프로젝트 107 + Input System 2)·headless 583/583을 통과했다. 실패·건너뜀·inconclusive 0, C# 경고·오류 0이다. 새 공유 26개·실제 장면 4개와 이전 세계 v13 거부 1개를 추가했다. 노트 Close의 Esc 전파를 실제 UI 검사로 발견해 입력 복귀 프레임까지 차단했다. 세부 로그·중간 실패·결함 주입·복원은 [ADR-610](ADR/ADR-610.md), 직접 확인은 [확인표](M5PrecognitionPlaytest.md)에 구분한다.

2026-12-14 M4 8단계 변경 전 기준 실행(`8696c33`, 기존 코드)은 EditMode 758/758, PlayMode 103/103(프로젝트 101 + Input System 2), headless 515/515가 통과했다. 모두 exit 0, 실패·건너뜀·inconclusive 0, Unity C# 경고·오류 0이다. 로그 경로와 새 검증 범위는 [ADR-608](ADR/ADR-608.md)에 기록했다.

최종 실행은 EditMode 767/767, PlayMode 105/105(프로젝트 103 + Input System 2), headless 524/524가 통과했다. 모두 exit 0, 실패·건너뜀·inconclusive 0, Unity C# 경고·오류 0이다. 로그는 `TestResults/m4-step8-{editmode,playmode}.*`, headless 프로젝트의 `TestResults/m4-step8-headless.trx`에 있다. 격리한 사본에서 의도적으로 넣은 결함 12종 모두 감지했고 복원 후 9/9·2/2가 통과했다. 중간 실패와 복원 근거는 [ADR-608](ADR/ADR-608.md)에 기록했다.

| Test ID | 테스트 | 최근 결과 | 날짜 | 커밋 |
|---|---|---|---|---|
| T_002·T_003·T_016 | `VerticalSliceTests` 명시적 재시작, 생존 후 재근무, 두 회차 파일 저장과 A 복구 4개 (EditMode·headless 공유) | Passed | 2026-12-14 | 1a2ac28 |
| T_004·T_007 Reduced | `VerticalSliceTests` 조사 여부 × 사고 지점 4개, 쪽지 기억·재독·소지 1개 (공유). 정식 사건 해결·증거 제출은 NotRun | Passed (Reduced) | 2026-12-14 | 1a2ac28 |
| T_007 Reduced·T_016 | `VerticalSlicePlayModeTests` 놓친 목격과 기억 표시, 사망·생존·Day 3 급여·F5/F8 2개 | Passed (T_007 Reduced) | 2026-12-14 | 1a2ac28 |
| UNITY_T001 | `UNITY_T001_EngineFreeAssembly_DoesNotReferenceUnity("PastFuture.Domain")` | Passed | 2026-11-25 | af4dd26 |
| UNITY_T001 | `UNITY_T001_EngineFreeAssembly_DoesNotReferenceUnity("PastFuture.Application")` | Passed | 2026-11-25 | af4dd26 |
| UNITY_T001 | `UNITY_T001_EngineFreeAsmdef_HasNoEngineReferencesFlag` | Passed | 2026-11-25 | af4dd26 |
| UNITY_T002 | `UNITY_T002_ProjectAsmdefs_FollowLayerRules` | Passed | 2026-11-25 | af4dd26 |
| UNITY_T002 | `UNITY_T002_ProjectAsmdefs_HaveNoCycles` | Passed | 2026-11-25 | af4dd26 |
| Handover ID 없음 | `LifetimeScope_DisposesRegisteredItemsInReverseOrder` | Passed | 2026-11-25 | a73aa29 |
| Handover ID 없음 | `LifetimeScope_DisposesChildrenBeforeOwnItems` | Passed | 2026-11-25 | a73aa29 |
| Handover ID 없음 | `LifetimeScope_CancelsOwnAndChildTokensOnDispose` | Passed | 2026-11-25 | a73aa29 |
| Handover ID 없음 | `LifetimeScope_DisposingChild_DoesNotCancelParent_AndDetachesChild` | Passed | 2026-11-25 | a73aa29 |
| Handover ID 없음 | `LifetimeScope_DisposeTwice_DisposesItemsOnce` | Passed | 2026-11-25 | a73aa29 |
| Handover ID 없음 | `LifetimeScope_RegisterOrCreateChildAfterDispose_Throws` | Passed | 2026-11-25 | a73aa29 |
| Handover ID 없음 | `LifetimeScope_RegisterNull_Throws` | Passed | 2026-11-25 | a73aa29 |
| Handover ID 없음 | `LifetimeScope_ThrowingItem_StillDisposesOthers_AndAggregatesErrors` | Passed | 2026-11-25 | a73aa29 |
| Handover ID 없음 | `CompositionRoot_CreatesApplicationScope_AndDisposesIt` | Passed | 2026-11-25 | a73aa29 |
| Handover ID 없음 | `PlayerMotorMathTests` 8개 (걷기·달리기 속도, 대각선 제한, 감속, 수직 입력 무시, 30/60 FPS 동일, 접지, 낙하) | Passed | 2026-11-26 | 9282b9e |
| Handover ID 없음 | `FirstPersonLookStateTests` 4개 (pitch 방향·제한, invertY, yaw 감기, 초기 pitch 읽기) | Passed | 2026-11-26 | 9282b9e |
| Handover ID 없음 (PlayMode) | `M1TestRoomMovementTests` 10개 (ADR-572 ValidationEvidence) | Passed | 2026-11-26 | 9282b9e |
| Handover ID 없음 (PlayMode) | `FirstPersonRigInputTests` 7개 (가상 키보드·마우스 → rig → motor) | Passed | 2026-11-26 | 15c6b8c |
| Handover ID 없음 (headless) | `EngineFreeAssemblies_LoadWithoutUnity_AndReferenceNoUnityAssembly` | Passed | 2026-11-25 | a450feb |
| Handover ID 없음 (headless) | `LifetimeScope_RunsHeadless_DisposesChildThenItemsAndCancels` | Passed | 2026-11-25 | a450feb |
| UNITY_T003 | `UNITY_T003_BootstrapSceneLoadedTwice_KeepsSingleCompositionRoot` (PlayMode) | Passed | 2026-11-26 | c19ebf3 |
| UNITY_T014 | `FallingHazardTests.UNITY_T014_RepeatedContactsAndNewColliderEpisodes_ConsumeDamageOnlyOnce` (등록된 화분의 실제 피해 소비 규칙, EditMode/headless) | Passed | 2026-12-08 | 43452b5 (ADR-596) |
| UNITY_T024 | `UNITY_T024_DuplicateEntityBinding_IsRejected_AndFirstKeepsAuthority` (EditMode), `UNITY_T024_DuplicateEntityView_IsRejected_AndOriginalKeepsAuthority` (PlayMode) | Passed | 2026-11-26 | 010a2f5 |
| UNITY_T023 | `UNITY_T023_SceneReload_OldBindingTokens_AreRejected` (PlayMode, binding token 수준) | Passed | 2026-11-26 | 010a2f5 |
| Handover ID 없음 | `EntityPresentationRegistryTests` 7개 (EntityId, 양방향 조회, 표현 중복, 잘못된 ID, 이전 token, UnbindAll, 기본 token) | Passed | 2026-11-26 | 010a2f5 |
| Handover ID 없음 (PlayMode) | `EntityBindingPlayModeTests` 3개 (테스트 방 바인딩, 파괴 시 해제, Bootstrap 경유 바인딩) | Passed | 2026-11-26 | 010a2f5 |
| Handover ID 없음 | `ItemPlacementTests` 10개 (규칙 6, 처리기 4). 2026-12-04 세계 change set 경유로 변경 (ADR-577), 같은 날 `SimulationCoordinator` 경유로 변경 (ADR-578). 2026-12-05 처리기 테스트에 경계 처리·`Refresh` 추가 (ADR-579). 같은 날 fixture가 Actor 10·11을 등록 (Actor 검사, ADR-581) | Passed | 2026-12-05 | 469de43 |
| Handover ID 없음 (PlayMode) | `ItemPickUpPlayModeTests` 3개 (E로 줍기·놓기와 착지, 사거리 밖 거부, 씬 재로드 뒤 계속 들고 있음). 2026-12-05 Command 처리까지 최대 10 프레임 대기 (ADR-579) | Passed | 2026-12-05 | 267a3f5 |
| Handover ID 없음 (PlayMode) | `AutoBootstrapTests` 2개 (테스트 실행 감지, Editor 자동 생성) | Passed | 2026-12-02 | 1b8f728 |
| Handover ID 없음 | `PhysicsObservationTests` 10개 (멈춘 위치, 이전 binding, episode 중복·정리·분리, Id·기록 크기 제한). 2026-12-04 세계 경유로 변경 (ADR-577), 같은 날 `SimulationCoordinator` 경유로 변경 (ADR-578). 2026-12-05 정지 위치가 phase 1 Command로 반영 (ADR-579) | Passed | 2026-12-05 | 267a3f5 |
| Handover ID 없음 (PlayMode) | `PhysicsObservationPlayModeTests` 3개 (처음 멈춘 위치, 떨어뜨린 상자 접촉·정지 위치, 씬 재로드 뒤 episode). 2026-12-05 줍기·놓기 결과 대기 (ADR-579) | Passed | 2026-12-05 | 267a3f5 |
| Handover ID 없음 (PlayMode, 측정) | `TimeScaleMeasurementTests` 2개 (스폰→복도 끝 14 m 걷기 4.75 s·달리기 2.68 s, 5/10/20/30배 환산 출력) | Passed | 2026-12-04 | 51fed08 |
| Handover ID 없음 | `WorldStateTests` 10개 (ID 범위, Session/Loop/LoopEntityRef, commit·revision·이벤트, 거부·예외 시 복원, NoChange, RevisionConflict·WrongLoop, IdAllocator, 미할당 ID·종류 불일치, 재귀 commit) (ADR-577). change set에 GameTime 추가 (ADR-578) | Passed | 2026-12-04 | 05e3d70 |
| Handover ID 없음 (headless) | `WorldChangeSet_CommitsAndRollsBack_Headless` (ADR-577). GameTime 인자 추가 (ADR-578) | Passed | 2026-12-04 | 05e3d70 |
| Handover ID 없음 | `GameClockTests` 9개 메서드·11 케이스 (Day 1 07:00·Day 2 19:00 계약, 20배 3분=1시간, 30/60/144 FPS 누적 오차, 배율 조정·입력 검증, pause token 중첩, heartbeat와 남은 예산, 상한 초과 예산 이월, commit 시각, 이른 시각 거부) (ADR-578) | Passed | 2026-12-04 | 05e3d70 |
| Handover ID 없음 | `GameClock_HoldTokens_Nest_FreezeTime_AndAreSeparateFromPauses` (hold token 중첩, 예산·heartbeat 정지, pause와 구분) (ADR-581) | Passed | 2026-12-05 | 469de43 |
| Handover ID 없음 (PlayMode) | `Bootstrapper_TicksTheClock_AndPauseStopsIt` (ADR-578) | Passed | 2026-12-04 | 05e3d70 |
| Handover ID 없음 | `CommandPipelineTests` 12개 (큐 접수와 다음 경계 처리·receipt·이벤트 전달, 같은 ID 중복·충돌, 형식·ID·type 거부, phase 1→2 순서, 경계 중 생긴 일은 다음 경계, heartbeat 경계의 제출, 정지 중 보류, handler 예외, 직접 commit·재진입 거부, 줍기 재검증, 정지 보고 재검증) (ADR-579, 예외·frame pass는 ADR-580) | Passed | 2026-12-05 | 267a3f5 |
| Handover ID 없음 (headless) | `PlayerCommand_RunsAtTheNextTick_Headless` (ADR-579) | Passed | 2026-12-05 | 267a3f5 |
| Handover ID 없음 | `EventSchedulerTests` 11개 메서드·14 케이스 (heartbeat 사이 정확한 시각, priority·일정 순서, 취소와 terminal 부활 금지, 연기와 stale entry, 거부된 묶음의 흔적 없음, 미래만, 효과·완료 원자성과 EffectRejected, handler 예외·없음, 이벤트가 건 이벤트, phase 2→4, 정지, 프레임 분할과 무관한 이력) (ADR-580) | Passed | 2026-12-05 | 267a3f5 |
| Handover ID 없음 (headless) | `ScheduledEvent_RunsAtItsExactTime_Headless` (ADR-580) | Passed | 2026-12-05 | 267a3f5 |
| Handover ID 없음 | `PlayerAndNpcCommands_NeedAnActorOfTheWorld_OtherSourcesMayNameNone` (CommandPipelineTests, 제출 시 `UnknownActor`) (ADR-581) | Passed | 2026-12-05 | 469de43 |
| LOOP_T001 | `LOOP_T001_NewSessions_HaveUniqueSessionIds_CarriedByTheirWorlds` | Passed | 2026-12-05 | 469de43 |
| LOOP_T003 | `LOOP_T003_FirstLoop_IsLoop001_AndStartsAtDay1_0700` | Passed | 2026-12-05 | 469de43 |
| LOOP_T010 | `LOOP_T010_SameDefinition_BuildsTheSameInitialWorld` | Passed | 2026-12-05 | 469de43 |
| Handover ID 없음 | `SessionLoopTests` 나머지 5개 (초기 세계와 `Validate`, 초기 이벤트는 시작 뒤·한 번, 잘못된 후보 세계 미활성, 테스트 정의 회차 즉시 Running, 선택 중 07:00 hold와 Command 처리) (ADR-581) | Passed | 2026-12-05 | 469de43 |
| LOOP_T004 | `LOOP_T004_StartRoom_OffersTheNineObjectsOfGdd51` | Passed | 2026-12-05 | 469de43 |
| LOOP_T005 | `LOOP_T005_ChoosingOneObject_RegistersOneAbility_ThenItsInitialEffect_ThenFreePlay` (5단계부터 Applied와 연필꽂이 들어 올리기 요청 1개 기대, ADR-584) | Passed | 2026-12-05 | 8257de9 |
| LOOP_T006 | `LOOP_T006_TwoObjectsChosenInTheSameBoundary_OnlyTheFirstIsConfirmed` | Passed | 2026-12-05 | 469de43 |
| LOOP_T007 | `LOOP_T007_RepeatedChoice_NeverRepeatsTheInitialEffect` | Passed | 2026-12-05 | 469de43 |
| Handover ID 없음 | `AbilitySelectionTests` 나머지 6개 (selector·선택지 검사, 선택 없는 회차, 효과·완료 원자성과 EffectRejected, handler 예외 HandlerFault, 효과 등록 1회, 두 번째 준비·대기 아닌 완료 거부) (ADR-582) | Passed | 2026-12-05 | 469de43 |
| Handover ID 없음 (headless) | `Loop001_ChoosesOneAbility_ThenTimeFlows_Headless` (ADR-581, ADR-582) | Passed | 2026-12-05 | 469de43 |
| Handover ID 없음 (PlayMode) | `Bootstrapper_StartsLoop001_FromTheTestRoomDefinition` (테스트 방 정의로 Loop 001, 주인공 900001 Actor. 5단계부터 AB_009 미리 선택 확인) (ADR-581, ADR-583) | Passed | 2026-12-05 | 8257de9 |
| UNITY_T035 | `UNITY_T035_PressF_MovesTheBoxWithoutPossession_ThenReleaseLetsItFallAndRest` (PlayMode, F로 3.4 m 밖 상자 조작, InWorld·HeldBy 없음, 놓으면 떨어져 정지 위치 기록) (ADR-583) | Passed | 2026-12-05 | 8257de9 |
| Handover ID 없음 (PlayMode) | 염력 PlayMode 나머지 3개 (20 kg 상자 `TooHeavy`, 사거리 밖 OutOfRange 종료, 씬 재로드 뒤 조작 유지) (ADR-583) | Passed | 2026-12-05 | 8257de9 |
| Handover ID 없음 (PlayMode) | `PhysicalEffect_LiftsItsItemOnce_AndNotAgainAfterASceneReload` (ADR-584) | Passed | 2026-12-05 | 8257de9 |
| Handover ID 없음 | `TelekinesisTests` 11개 (점유 없는 조작, 거부 사유, 능력 소유자·초기 효과 뒤, 처리 시점 거리·binding, 줍기가 조작 종료, 조작 중 정지 거부, 종료 규칙, 기록 제한, 거부 시 흔적 없음, 질량 1회 선언, `PreselectedTestOnly`) (ADR-583) | Passed | 2026-12-05 | 8257de9 |
| Handover ID 없음 | `TelekinesisInitialEffectTests` 4개 (연필꽂이 들어 올리기 요청과 완료 한 transaction, 다른 선택은 요청 없음, 현재 view의 1회 보고, occurrence당 1회) (ADR-584) | Passed | 2026-12-05 | 8257de9 |
| Handover ID 없음 (headless) | `PencilHolder_LiftsOnce_ThenTelekinesisControlsWithoutPossession_Headless` (ADR-583, ADR-584) | Passed | 2026-12-05 | 8257de9 |
| LOOP_T011 | `LOOP_T011_ScheduledAccidentDeath_IsRecorded_TheWorldStops_ThenTheNextLoopStarts` (`Test.FatalAccident` 사망, 종료 시각에서 정지, Loop 002) (ADR-585) | Passed | 2026-12-06 | 0d1129a |
| LOOP_T012 | `LOOP_T012_DeathFromAnotherCause_RecordsThatCause` (Debug 사망 원인 기록) (ADR-585) | Passed | 2026-12-06 | 0d1129a |
| LOOP_T017 | `LOOP_T017_RestartKeyThenCancel_KeepsTheLoop` (PlayMode, F10 → N 취소, 세계 유지) (ADR-587) | Passed | 2026-12-06 | 0d1129a |
| LOOP_T018 | `LOOP_T018_ConfirmedRestart_StartsANewLoop_WithAFreshWorldAndANewChoice` (ADR-585) | Passed | 2026-12-06 | 0d1129a |
| LOOP_T021 | `LOOP_T021_WhatTheProtagonistLearned_IsKeptWithItsOrigin_AndTheNewWorldKnowsNothing` (ADR-586) | Passed | 2026-12-06 | 0d1129a |
| LOOP_T024 | `LOOP_T024_ItemsAndAbilityEffects_OfALoop_AreNotCarriedIntoTheNext` (ADR-585) | Passed | 2026-12-06 | 0d1129a |
| LOOP_T027 | `LOOP_T027_ActorKilledInALoop_IsAliveInTheNext_AndCannotActWhileDead` (테스트 NPC 900002) (ADR-585) | Passed | 2026-12-06 | 0d1129a |
| LOOP_T032 | `LOOP_T032_TheSameClaimFromDifferentLoops_KeepsEachOrigin` (ADR-586) | Passed | 2026-12-06 | 0d1129a |
| LOOP_T033 | `LOOP_T033_RepeatedEndRequests_StartExactlyOneNewLoop` (ADR-585) | Passed | 2026-12-06 | 0d1129a |
| LOOP_T034 | `LOOP_T034_FailedNewWorld_KeepsEverything_AndTheSameTransitionIsRetried` (ADR-585) | Passed | 2026-12-06 | 0d1129a |
| LOOP_T035 | `LOOP_T035_InvalidNewWorld_IsNeverActivated` (ADR-585) | Passed | 2026-12-06 | 0d1129a |
| LOOP_T040, LOOP_T043 | `LOOP_T040_LOOP_T043_OldLoopServicesAndBindings_ChangeNothingInTheNewLoop` (EditMode, 이전 서비스·binding·물리 보고) (ADR-585) | Passed | 2026-12-06 | 0d1129a |
| LOOP_T055 (축소판), LOOP_T056 | `LOOP_T055_Reduced_LOOP_T056_HundredTransitions_LeaveNothingBehind_AndNeverRepeatAnId` (100회 전환 뒤 handler·구독·hold·대기 Command 0, ID 중복 없음. 메모리 측정 없음 → 원래 LOOP_T055는 NotRun) (ADR-585) | Passed | 2026-12-06 | 0d1129a |
| Handover ID 없음 | `LoopTransitionTests` 나머지 4개 (같은 순간 사망 우선, 재시작 최신 상태 검사, Debug 사망 source 제한·1회 확정, 초기 세계 회차 상태·초기 Actor) (ADR-585) | Passed | 2026-12-06 | 0d1129a |
| Handover ID 없음 | `KnowledgeInheritanceTests` 나머지 3개 (병합 불변성·(loop, key) 중복, 살아 있는 Actor만 학습·첫 획득 유지, 실패한 전환은 병합 안 함) (ADR-586) | Passed | 2026-12-06 | 0d1129a |
| Handover ID 없음 (PlayMode) | `LoopControlsPlayModeTests` 나머지 2개 (F9 → Loop 002·씬 재로드·다시 F9 → Loop 003, F10+Y → Loop 002·상자 InWorld) (ADR-587) | Passed | 2026-12-06 | 0d1129a |
| Handover ID 없음 (headless) | `DeathThenRestart_StartLoop003_WithAFreshWorldAndTheKnowledge_Headless` (ADR-585, ADR-586) | Passed | 2026-12-06 | 0d1129a |
| LOOP_T008, SAVE_T008 | `LOOP_T008_SAVE_T008_SavedRightAfterTheChoice_KeepsTheChoice_AndAllowsNoOther` (ADR-588) | Passed | 2026-12-06 | 9389824 |
| LOOP_T009 | `LOOP_T009_LoadedAfterTheInitialEffect_DoesNotApplyItAgain` (ADR-588) | Passed | 2026-12-06 | 9389824 |
| SAVE_T001 | `SAVE_T001_NewSession_SavesAValidGeneration` (ADR-588) | Passed | 2026-12-06 | 9389824 |
| SAVE_T002 | `SAVE_T002_Continue_LoadsTheSameLoop_InTheNextExecutionGeneration` (같은 실행 안에서 새 store로 불러오기. 게임 재실행 뒤 Continue UI는 없음) (ADR-588) | Passed | 2026-12-06 | 9389824 |
| SAVE_T003 | `SAVE_T003_SaveAndLoad_KeepTheLogicalState` (ADR-588) | Passed | 2026-12-06 | 9389824 |
| SAVE_T005 | `SAVE_T005_ADeadNpc_StaysDead` (ADR-588) | Passed | 2026-12-06 | 9389824 |
| SAVE_T013 | `SAVE_T013_ACompletedEvent_DoesNotRunAgain` (ADR-588) | Passed | 2026-12-06 | 9389824 |
| SAVE_T014 | `SAVE_T014_EventsAtTheSameTime_KeepTheirOrder` (ADR-588) | Passed | 2026-12-06 | 9389824 |
| SAVE_T015 | `SAVE_T015_ACancelledEvent_IsNotActivatedAgain` (ADR-588) | Passed | 2026-12-06 | 9389824 |
| SAVE_T018 | `SAVE_T018_TheOldRuntime_CannotReachTheLoadedWorld` (동기 Command 기준. async 작업은 아직 없음) (ADR-588) | Passed | 2026-12-06 | 9389824 |
| SAVE_T021 | `SAVE_T021_ACaptureFailure_KeepsTheLastSave` (ADR-588) | Passed | 2026-12-06 | 9389824 |
| SAVE_T022 | `SAVE_T022_ASnapshotThatCannotBeWritten_KeepsTheLastSave` (ADR-589) | Passed | 2026-12-06 | 9389824 |
| SAVE_T023 | `SAVE_T023_AWriteError_IsReported_AndTheLastSaveIsKept` 3 case (IOException 주입. 실제 디스크 부족 재현은 NotRun) (ADR-589) | Passed | 2026-12-06 | 9389824 |
| SAVE_T024, SAVE_T025, SAVE_T026 | `SAVE_T024_SAVE_T025_SAVE_T026_StoppedBeforeHeadIsReplaced_ThePreviousGenerationIsCurrent` 5 case (fault injection. 전원 차단은 NotRun) (ADR-589) | Passed | 2026-12-06 | 9389824 |
| SAVE_T027 | `SAVE_T027_StoppedRightAfterHeadIsReplaced_TheNewGenerationIsCurrent` (ADR-589) | Passed | 2026-12-06 | 9389824 |
| SAVE_T028 | `SAVE_T028_ADamagedFile_FailsItsHash_AndIsNotLoaded` 5 case (ADR-589) | Passed | 2026-12-06 | 9389824 |
| SAVE_T029 | `SAVE_T029_AMissingRequiredFile_BlocksTheLoad` 3 case (ADR-589) | Passed | 2026-12-06 | 9389824 |
| SAVE_T030 | `SAVE_T030_ADamagedHead_IsRecovered_FromTheHighestCommittedGeneration_NotTheNewestFile` 2 case (ADR-589) | Passed | 2026-12-06 | 9389824 |
| SAVE_T032 | `SAVE_T032_AnOlderSaveRequest_DoesNotOverwriteANewerGeneration` (ADR-589) | Passed | 2026-12-06 | 9389824 |
| SAVE_T033, SAVE_T037 | `SAVE_T033_SAVE_T037_SavedAfterTheDeath_TheLoadResumesTheSameTransition` (ADR-590) | Passed | 2026-12-06 | 9389824 |
| SAVE_T034, SAVE_T035 | `SAVE_T034_SAVE_T035_ResumingATransition_ArchivesAndInheritsOnce` (C 저장 중 중단 주입) (ADR-590) | Passed | 2026-12-06 | 9389824 |
| SAVE_T036 | `SAVE_T036_WhenTheNextWorldCannotBePrepared_TheEndedLoopIsSavedAndKept` (ADR-590) | Passed | 2026-12-06 | 9389824 |
| SAVE_T038 | `SAVE_T038_SavedAfterTheNewLoopStarted_TheLoadIsInTheNewLoop` (ADR-590) | Passed | 2026-12-06 | 9389824 |
| SAVE_T039 | `SAVE_T039_AnOlderSaveFromBeforeTheDeath_IsNotActivatedInsteadOfTheEndedLoop` (ADR-589) | Passed | 2026-12-06 | 9389824 |
| SAVE_T047 | `SAVE_T047_ANewerSaveFormat_IsNeitherLoadedNorOverwritten` 3 case, `SAVE_T047_AModuleOfAnotherSchema_IsNotLoaded` (ADR-589) | Passed | 2026-12-06 | 9389824 |
| SAVE_T048 | `SAVE_T048_ASaveOfOtherContent_IsNotLoaded` (거부만. 버전 정책·이전은 없음) (ADR-588) | Passed | 2026-12-06 | 9389824 |
| SAVE_T059 (축소판) | `SAVE_T059_Reduced_TwentyTransitionsWithSaves_LeaveNoExtraFilesOrIds` (20회 전환, 파일·ID만. 100회·메모리 측정 없음 → 원래 SAVE_T059는 NotRun) (ADR-589) | Passed | 2026-12-06 | 9389824 |
| Handover ID 없음 | `SaveStoreTests` 나머지 5개 (HEAD·최고 세대 손상 시 후퇴 없음, strict JSON, 이전 3세대 보존, 저장 없음, 다른 세션 거부) (ADR-589) | Passed | 2026-12-06 | 9389824 |
| Handover ID 없음 | `SessionSaveTests` 나머지 2개 (선택 대기 중 저장 → hold 유지, 안정 경계가 아니면 capture 없음) (ADR-588) | Passed | 2026-12-06 | 9389824 |
| Handover ID 없음 | `CompositionRootSaveTests` 2개 (저장 폴더 없음 → 거부, 요청 지연·불러오기 교체·전환 A/C) (ADR-590) | Passed | 2026-12-06 | 9389824 |
| Handover ID 없음 | `ThirdPartyJson_IsUsedOnlyByInfrastructure` (ADR-588) | Passed | 2026-12-06 | 9389824 |
| Handover ID 없음 (PlayMode) | `SaveLoadPlayModeTests` 3개 (F5→F8 든 상자 복원, 정지 위치 재수화, 저장 없는 F8) (ADR-590) | Passed | 2026-12-06 | 9389824 |
| Handover ID 없음 (headless) | `SaveLoadAndResumeATransition_Headless` (ADR-588, ADR-590) | Passed | 2026-12-06 | 9389824 |
| LOOP_T050 | `LOOP_T050_APredictedNpcDeath_LeavesTheActualNpcAlive_AndTheActualLoopUntouched` (AB_007 실험 sandbox) (ADR-591) | Passed | 2026-12-06 | 6edebef |
| SAVE_T019 | `SAVE_T019_ASaveAfterAPrediction_HoldsOnlyTheActualState` (예측이 동기라 "예측 중 저장"은 생기지 않음. 예측 뒤 저장만) (ADR-591) | Passed | 2026-12-06 | 6edebef |
| T_015 | `T_015_APredictionIsTheFutureOfItsSource_AndAChangedWorldMakesItStale` (ADR-591) | Passed | 2026-12-06 | 6edebef |
| Handover ID 없음 | `PredictionSandboxTests` 나머지 6개 (입력 없는 실제 진행과 일치, 거부 3종·horizon 범위, 선택 대기 TimeHeld, 경계 예산, 규칙 예외 Faulted, 50회 반복) (ADR-591) | Passed | 2026-12-06 | 6edebef |
| Handover ID 없음 (headless) | `APredictedDeath_StaysInTheSandbox_Headless` (ADR-591) | Passed | 2026-12-06 | 6edebef |
| Handover ID 없음 (PlayMode) | `LocalTimeExperimentTests` 5개 (AB_001 실험: 정지·재개 속도, 정지 물체 장애물·충격 미축적, 정지 물체 sleep, 0.25 감속 궤적, 감속 물체 충격량) (ADR-592) | Passed | 2026-12-06 | 6edebef |
| UNITY_T010 | `UNITY_T010_GameClockAt20x_LeavesPhysicsSpeedUnchanged` (PlayMode. 1배·20배에서 상자 낙하 27 fixed step, 실제 0.529·0.540 s, 게임 529·10,796 ms) | Passed | 2026-12-04 | 05e3d70 |
| UNITY_T049 | Windows Development Build → 실제 실행/Profiler | NotRun (빌드만 성공, Windows 장비 없음, 이월) | - | - |
| UNITY_T008 | `UNITY_T008_BootstrapRestartedInSameDomain_CreatesFreshRootAndDisposesPrevious` (PlayMode, 같은 도메인 재시작 범위) | Passed | 2026-11-26 | c19ebf3 |

- 이전 실행: 2026-12-09 M4 4단계(ADR-604, 8f77c1a). Editor를 닫은 상태라 원래 프로젝트 batchmode. 기준 EditMode 647/647·headless 411/411, 직전 PlayMode 90/90. 최종 EditMode 691/691(`m4-step4-editmode-final.*`)·PlayMode 98/98(PastFuture 96 + Input System 2)(`m4-step4-playmode-final.*`)·headless 454/454(`m4-step4-headless-final.trx`), exit 0·failed/inconclusive/skipped 0·C# 경고/오류 0. 새 공유 JournalTests 43개·실제 노트 PlayMode 8개. 음성 확인 headless 7종·Unity 3종에서 감지 못한 변조 2개(노트 Pause token 단독, 염력 drive guard)를 찾아 테스트를 보강한 뒤 감지를 확인했다. 사본 복원 후 노트 PlayMode 8/8. 상세 ADR-604.
- 이전 실행: 2026-12-09 M4 3단계(ADR-603, 8f77c1a). 원래 프로젝트 EditMode 647/647·PlayMode 90/90(PastFuture 88 + Input System 2, 첫 전체 실행)·headless 411/411, exit 0·failed/inconclusive/skipped 0·C# 경고/오류 0. 기준 EditMode 608/608·headless 373/373, 직전 PlayMode 82/82. 새 공유 StreamingAndSpatialTests 38개·실제 streaming PlayMode 8개·세계 v9 거부 1개. 로그 `TestResults/m4-step3-{baseline-,}editmode.*`, `m4-step3-playmode.*`, headless `m4-step3-headless-final.trx`. 음성 확인 headless 10종·Unity 3종은 assertion 실패를 감지하고 사본 복원 후 각각 38/38·8/8 통과했다. 최종 App scope 소유 연결 뒤 원본 전체 PlayMode 90/90(`m4-step3-playmode-final.*`)·동기화한 Unity 사본 8/8도 exit 0·C# 경고/오류 0으로 통과했다. 상세 실패 이력/한계 ADR-603.
- 이전 실행: 2026-12-09 M4 2단계(ADR-602, 8f77c1a). 원래 프로젝트 EditMode 608/608·PlayMode 82/82(PastFuture 80 + Input System 2, 첫 전체 실행)·headless 373/373, exit 0·failed/inconclusive/skipped 0·C# 경고/오류 0. 기준 EditMode 561/561·headless 330/330, 직전 PlayMode 74/74. 로그 `TestResults/m4-step2-{baseline-,}editmode.*`, `m4-step2-playmode.*`, `m4-step2-pose-playmode.*`, headless `m4-step2-{baseline-,}headless.trx`. 새 `PlayerPoseTests` 43개 공유, 원본 장면 시작 자세 검증 3개, 실제 장면 PlayMode 8개, 이전 세계 v8 거부 1개 추가. 별도 사본 음성 확인 headless 9종·Unity 2종 모두 실제 assertion 실패를 감지했고 원본 소스를 복원했다. Unity 사본 복원 후 8/8도 통과했다. 중간 실패·한계·상세 근거는 ADR-602.
- 이전 실행: 2026-12-08 M3 3단계(43452b5). 원래 프로젝트 EditMode 326/326, PlayMode 55/55(PastFuture 53 + Input System 2, 첫 실행), headless 114/114. 모두 exit 0, failed/inconclusive/skipped 0, C# 경고·오류 0. 기준 EditMode 287/287·headless 76/76. 로그 `TestResults/m3-step3-{baseline-,}editmode.*`, `m3-step3-playmode.*`, headless `m3-step3-{baseline-,}headless.trx`. Handover ID 없음: `NpcSocialTests` 38개 공유, SAVE_T047은 세계 1/2/3/5와 세션 1/3 거부 6케이스. 음성 확인 8종 실제 실패와 원본 diff 일치, 상세 ADR-595.
- 이전 실행: 2026-12-08 M3 2단계(43452b5). 원래 프로젝트 EditMode 287/287, PlayMode 최종 55/55(PastFuture 53 + Input System 2), headless 76/76. 모두 exit 0, failed/inconclusive/skipped 0, C# 경고·오류 0. `TestResults/m3-step2-editmode.*`, `m3-step2-playmode-final.*`, headless `m3-step2-headless.trx`. Handover ID 없음: `KnowledgeFlowTests` 40개를 같은 소스로 Unity/headless에서 실행. SAVE_T047은 세계 1/2/4와 세션 1/3 거부 5케이스. 음성 확인 8종과 복원 diff 일치, 상세 ADR-594.
- PlayMode 최초는 54/55(exit 2), 기존 `PlayerMotor_TallBlock_BlocksMovement` 1개가 장애물 미도달로 실패했다. 원인 미확인. 해당 fixture 단독 10/10 및 전체 재실행 55/55를 확인했다. 이동 코드·테스트 조건은 수정하지 않았다. 최초 로그 `m3-step2-playmode.*`, 단독 `m3-step2-movement-recheck.*`를 보존했다.
- 이전 실행: 2026-12-07 M3 1단계(43452b5). 원래 프로젝트 batchmode EditMode 244/244, PlayMode 55/55(PastFuture 53 + Input System 2), headless 36/36. 모두 exit 0, failed/inconclusive/skipped 0, C# 경고·오류 0건. 기준은 217/217·55/55·10/10. 로그 `TestResults/m3-{baseline-,}editmode.*`, `TestResults/m3-{baseline-,}playmode.*`, headless `Tools/Headless/PastFuture.Tests.Headless/TestResults/m3-headless.trx`. 새 테스트와 음성 확인 5종은 ADR-593. `.meta`는 원래 프로젝트 Unity가 생성.
- Handover ID 없음: `NpcRoutineTests` 26개 Passed(동일 소스를 EditMode/headless에서 실행). SAVE_T047은 세계 스키마 1·3 거부를 확인(현재 2).

- 실행 명령은 [DevelopmentRules.md](DevelopmentRules.md) 5절. 결과 파일 `TestResults/editmode.xml`은 Git에서 제외된다.
- 위반을 일부러 넣은 실행(Presentation→Infrastructure, Application 엔진 참조 허용)에서 `FollowLayerRules`, `HasNoEngineReferencesFlag`가 Failed. 되돌린 뒤 5/5 Passed.
- `HaveNoCycles`의 실패 사례는 실행하지 못했다 (Unity가 순환 asmdef를 컴파일 단계에서 거부).
- headless: 2026-11-25 `dotnet test` ([DevelopmentRules.md](DevelopmentRules.md) 5절) 2/2 Passed, exit 0, 빌드 경고 0건.
- UNITY_T003/T008: 2026-11-26 PlayMode 자동 테스트 2/2 Passed (ADR-565). UNITY_T008은 Domain Reload를 끈 Play 반복과 같은 조건(같은 도메인에서 재시작)만 다룬다. Editor Play/Stop 버튼 반복은 자동화하지 않았다. 음성 확인(중복 검사·해제 제거)에서 둘 다 Failed, 되돌린 뒤 Passed.
- 이전 실행: 2026-12-06 M2 8단계 변경 후. scratchpad 사본에서 batchmode 실행. EditMode 217/217 Passed(새 테스트 9개). PlayMode 55/55 Passed(PastFuture 53, Input System 패키지 2). exit 0, 프로젝트 컴파일 경고·오류 0건. headless 10/10 Passed(원래 프로젝트). .NET 하네스 188/188(건너뜀 0). 새 `.meta` 6개(파일 4, 폴더 2)는 사본에서 Unity가 만든 것을 복사했다. 음성 확인은 ADR-591(8개). ADR-592 실험 테스트는 음성 확인을 하지 않았다
- 같은 날 M2 7단계 변경 후. scratchpad 사본에서 batchmode 실행. EditMode 208/208 Passed(새 테스트 53개). PlayMode 50/50 Passed(PastFuture 48, Input System 패키지 2). exit 0, 프로젝트 컴파일 경고·오류 0건. headless 9/9 Passed(원래 프로젝트). 새 `.meta` 24개(파일 19, 폴더 5)와 다시 생성한 `M1_TestRoom.unity`(MonoBehaviour 1개 추가), `packages-lock.json`(Newtonsoft 항목)은 사본에서 Unity가 만든 것을 복사했다. 테스트 뒤 실제 `persistentDataPath`에 저장 폴더가 생기지 않았다. 음성 확인은 ADR-588~590.
- 2026-12-06 M2 6단계 변경 후. scratchpad 사본에서 batchmode 실행. EditMode 155/155 Passed(새 테스트 19개). PlayMode 47/47 Passed(PastFuture 45, Input System 패키지 2). exit 0, 프로젝트 컴파일 경고·오류 0건. headless 8/8 Passed(원래 프로젝트). 새 `.meta` 24개(파일 21, 폴더 3)와 다시 생성한 `M1_TestRoom.unity`(MonoBehaviour 1개 추가)는 사본에서 Unity가 만든 것을 복사했다. 음성 확인은 ADR-585~587.
- 2026-12-05 M2 5단계 변경 후. 사용자가 원래 프로젝트를 Editor로 열고 있어 scratchpad 사본에서 batchmode 실행. EditMode 136/136 Passed(새 테스트 15개). PlayMode 44/44 Passed(PastFuture 42, Input System 패키지 2). exit 0, 컴파일 경고·오류 0건. headless 7/7 Passed(원래 프로젝트). 새 `.meta` 18개(파일 17, 폴더 1)와 다시 생성한 `M1_TestRoom.unity`는 사본에서 Unity가 만든 것을 복사했다. 음성 확인은 ADR-583·584.
- 같은 날 4단계 변경 후. 사용자가 원래 프로젝트를 Editor로 열고 있어 scratchpad 사본에서 batchmode 실행. EditMode 121/121 Passed(새 테스트 20개). PlayMode 39/39 Passed(PastFuture 37, Input System 패키지 2). exit 0, 컴파일 경고·오류 0건. headless 6/6 Passed(원래 프로젝트). 새 `.meta` 25개(파일 19, 폴더 6)는 사본에서 Unity가 만든 것을 복사했다. 음성 확인은 ADR-581·582.
- 같은 날 3b 변경 후. 사용자가 원래 프로젝트를 Editor로 열고 있어 scratchpad 사본에서 batchmode 실행. EditMode 101/101 Passed. PlayMode 38/38 Passed(PastFuture 36, Input System 패키지 2). exit 0, 컴파일 경고·오류 0건. headless 5/5 Passed(원래 프로젝트). 새 `.meta` 7개는 사본에서 Unity가 만든 것을 복사했다. 음성 확인은 ADR-580.
- 같은 날 3a 변경 후: EditMode 87/87, PlayMode 38/38, headless 4/4. 새 `.meta` 14개 복사. 음성 확인은 ADR-579.
- 이전 실행: 2026-12-04 M2 2단계 변경 후. 사용자가 원래 프로젝트를 Editor로 열고 있어 scratchpad 사본에서 batchmode 실행. EditMode 75/75 Passed. PlayMode 38/38 Passed(PastFuture 36, Input System 패키지 2). exit 0, 컴파일 경고·오류 0건. headless 3/3 Passed(원래 프로젝트). 새 `.meta`는 사본에서 Unity가 만든 것을 원래 프로젝트로 복사했다. 음성 확인은 ADR-578.
- 원래 프로젝트 Editor: 2026-11-26 새 코드 컴파일(오류·경고 0)과 `M1_TestRoom` Play(콘솔 오류 없음)를 확인했다 (ADR-572).
- 위 표에 없는 Handover의 모든 Test ID는 NotRun이다.

- 2026-12-10 M4 5단계(ADR-605, 2fc3521): 원래 프로젝트(Editor 꺼짐) batchmode. 수정 전 PlayMode에서 기존 `F8_PutsAnItemAtItsSavedRestingPlace…` 1건 간헐 실패(최종 두 번의 전체 실행에서는 통과). 최종 EditMode 717/717(`m4-step5-editmode-final.*`), PlayMode 100/100(`m4-step5-playmode-final.*`), headless 478/478(`m4-step5-headless-final.trx`), failed/inconclusive/skipped 0. 새 공유 `TestMysteryTests` 24개·PlayMode `TestMysteryPlayModeTests` 2개(Handover ID 없음). 음성 확인 scratchpad `neg605` headless 10종 모두 감지(보강 2), 원본과 `diff -rq` 일치. 직접 플레이 NotRun.
- 2026-12-08 M3 7단계(ADR-599, 974f897): 원래 프로젝트(Editor 꺼짐) batchmode. 기준 EditMode 463/463·headless 238/238. 수정 후 EditMode 500/500(463 + 새 36 + SAVE_T047 사례 1, `world 7` → `world 6`·`world 8`), PlayMode 71/71(PastFuture 69 + Input System 2, 새 PlayMode 없음), headless 274/274, 모두 실패/건너뜀/inconclusive 0·C# 경고/오류 0·exit 0. Handover ID 없음: `ConditionalEventTests` 19개 메서드·32 케이스, `MainScenarioEventsTests` 4개(공유). 로그 `m3-step7-baseline-editmode.*`, `m3-step7-editmode.*`, `m3-step7-playmode.*`, headless `m3-step7-{baseline-,}headless.trx`. 음성 확인 상세 ADR-599.
- 2026-12-09 M4 1단계(ADR-601, 8f77c1a): 원래 프로젝트(Editor 꺼짐) batchmode. 기준 EditMode 552/552·PlayMode 72/72·headless 325/325(`m4-step1-baseline-*`). 장면 생성·Build 목록 exit 0(`m4-step1-scene.log`, `m4-step1-buildscenes.log`). 수정 후 EditMode 561/561(`m4-step1-editmode2.*`), PlayMode 74/74(72 + 새 2, `m4-step1-playmode4.*`), headless 330/330, 모두 실패/건너뜀/inconclusive 0·C# 경고/오류 0·exit 0. 중간 실패: headless 2(Validate 메시지 형식, 기존 0.4 kg 선언과 콘텐츠 질량 충돌), PlayMode 8(테스트용 시작 정의 override가 M3 장면에도 적용 → Bootstrap 장면 한정으로 수정, Loop 002 들어 올리기를 프레임으로 기다림 → 실제 시간), 73/74(StartRoom 로드를 120프레임만 기다림 → 실제 시간 10초), 1회 중단(batchmode에서 `WaitForEndOfFrame` 스크린샷이 돌아오지 않음 → 스크린샷 제거, 해당 Unity 프로세스 종료). Handover ID 없음: `StartRoomContentTests` 5개(공유), `DevelopmentStartupTests` 새 3개·사례 변경, `StartRoomPlayModeTests` 2개. 음성 확인 headless(`/private/tmp/claude-501/s/382960849644/scratchpad/pf-neg`) 4종: N1 질량 선언 제거 8 Failed, N2 Validate 질량 검사 제거 1, N3 종이 6 g 2, N4 정의에서 질량 제거 4. Unity(scratchpad 사본, `StartRoomPlayModeTests`만) 2종: U1 선택 대기 중 줍기 차단 제거 2/2 Failed(책이 `HeldBy(Entity#1)`, Loop 002에서 E가 선택과 줍기를 함께 해 들어 올리기 0회), U2 모든 능력 선택 가능 1/2 Failed(미구현 대상이 playable). 복원 후 같은 사본 2/2 Passed. 사본 복원 후 원본과 `diff -rq` 소스 차이 없음(Unity가 만든 `.vscode/settings.json`·`.slnx` 제외), 사본 삭제.
- 2026-12-08 M3 8단계(ADR-600, d6ed530): 원래 프로젝트(Editor 꺼짐) batchmode. 기준은 ADR-599 결과(0591d82 = 974f897 코드)이며 다시 실행하지 않았다. 수정 후 EditMode 552/552(첫 실행 551/552: `DevelopmentStartupTests` NPC 수 기대값, 테스트 수정 후 재실행), PlayMode 72/72(71 + 새 1), headless 325/325, 모두 실패/건너뜀/inconclusive 0·C# 경고/오류 0·exit 0. Handover ID 없음: `WitnessTests` 49 케이스(공유), `PlayContent_WhoSeesTheRescuer_DependsOnWhereThePlayerStands` 2, PlayMode `TelekinesisDuringTheFall_FromTheSpawn_IsSeenByTheBystanderOnly_AndCreditsTheRescue`. 로그 `m3-step8-editmode.*`, `m3-step8-playmode.*`, `m3-step8-scene.log`. 음성 확인 headless 11종·Unity 1종(ADR-600).
- 2026-12-08 M3 6단계(ADR-598, 8017c4e): 원래 프로젝트(Editor 꺼짐) batchmode. 장면 생성 exit 0. EditMode 463/463, PlayMode 첫 실행 70/71(기존 `UNITY_T010` 1개 실패: 1배 측정 1 step·0초) → 같은 소스로 해당 fixture 단독 3/3, 전체 재실행 71/71(PastFuture 69 + Input System 2), headless 238/238, 최종 모두 실패/건너뜀/inconclusive 0·C# 경고/오류 0·exit 0. 새 `CausalChainPlayContentTests` 4개(공유)·`DevelopmentStartupTests` 11개·`CausalChainScenePlayModeTests` 6개. 로그 `m3-step6-editmode.*`, `m3-step6-playmode-first.*`, `m3-step6-gameclock-recheck.*`, `m3-step6-playmode.*`. 음성 확인 상세 ADR-598.
- 2026-12-08 M3 5단계(ADR-597, 43452b5): 원래 프로젝트(Editor 꺼짐) batchmode. 수정 후 EditMode 448/448, PlayMode 65/65(PastFuture 63 + Input System 2), headless 234/234, 모두 실패/건너뜀/inconclusive 0·C# 경고/오류 0·exit 0. 첫 실행의 Inconclusive 1(SAVE_T047 world 6이 현재 스키마)과 PlayMode 실패 1(transform 대신 body 위치를 읽어야 함)은 테스트를 고친 뒤 재실행. 새 공유 테스트 `CausalChainTests` 40개 + 기존 `CausalTraceTests` 30개 headless 링크, 실제 물리 PlayMode 2개, 음성 확인 10종. 로그 `m3-step5-editmode.*`, `m3-step5-playmode.*`, headless `m3-step5-headless.trx`.
- 2026-12-08 M3 4단계(ADR-596, 43452b5): 원래 프로젝트 수정 전 EditMode 326/326·headless 114/114, 수정 후 EditMode 377/377·PlayMode 63/63(PastFuture 61 + Input System 2, 첫 전체 실행)·headless 164/164, 모두 실패/건너뜀 0·C# 경고/오류 0·exit 0. 실제 파일 저장/복원 중 낙하와 염력의 pose/velocity/control 및 같은 피해 결과 검증. 로그 `m3-step4-baseline-editmode.*`, `m3-step4-editmode.*`, `m3-step4-playmode.*`, headless `m3-step4-{baseline-,}headless.trx`.
- 새 `FallingHazardTests` 50개(EditMode/headless 동일 소스, UNITY_T014 1개 외 Handover ID 없음), `FallingPotPlayModeTests` 8개(Handover ID 없음), 세계 v4 Unsupported 저장 검사 1개. 중간 fixture 6/7의 시계 확정 경계 검증식 오류를 수정한 뒤 7/7 통과했고, 이후 염력 중 복원 사례를 더해 최종 전체 63/63. 상세 ADR-596.
- 음성 확인: `/private/tmp/pastfuture-m3-pot-negative` 정상 50/50. 피해 dedup/충돌 임계값/부상 중단/세대/binding/속도 저장/부상 저장/저장 checkpoint/부상 Command 차단 변조 9종에서 각각 2/2/3/1/4/3/3/2/1 Failed·exit 1. 전부 실제 테스트 실패이며 finally 복원 후 런타임·Physics 테스트 원본 diff 일치. `.meta`는 Unity가 생성했고 씬/Packages/ProjectSettings/원본 Handover 변경 없음.

## 4. M1 진행 (Handover 4절 M1)

| 단계 | 상태 | 근거 |
|---|---|---|
| 1. PlayMode 테스트 어셈블리, UNITY_T003/T008 | 완료 (c19ebf3) | ADR-565. PlayMode 2/2, EditMode 14/14 Passed (2026-11-26, 사본) |
| 2. 방·복도 테스트 씬, 입력, `CharacterController` 이동, 카메라 | 자동 테스트 완료 (9282b9e, 입력 활성 상태 수정 ab66634, 입력 연결 테스트 15c6b8c), 조작감 NotRun | ADR-572. EditMode 26/26, PlayMode 12/12 Passed (2026-11-26, 사본). Editor에서 직접 플레이해 보는 확인은 사용자 몫 |
| 3. Entity ID ↔ GameObject 연결 등록부 (UNITY_T024) | 완료 (010a2f5) | ADR-573. EditMode 34/34, PlayMode 26 Passed·2 Skipped(패키지 테스트) (2026-11-26, 사본). 음성 확인 포함 |
| 4. 물건 줍기·놓기 Command | 자동 테스트 완료 (b44ee53, Editor 자동 Bootstrap 1b8f728), 직접 플레이 NotRun | ADR-574. EditMode 44/44, PlayMode 31/31 (2026-12-02, 원래 프로젝트 batchmode). 음성 확인 포함 |
| 5. 물리 결과(`PhysicsObservation`) 제출 | 완료 (a39d928) | ADR-575. EditMode 54/54, PlayMode 34/34 (2026-12-03, 원래 프로젝트 batchmode). 음성 확인 포함 |
| 6. 시간 배율 초기 측정 | 자동 측정 완료 (51fed08), 사람 플레이 측정 NotRun | ADR-576. 테스트 방 14 m 걷기 4.75 s, 달리기 2.68 s → 20배에서 95·54 게임초. 도시 규모는 계산값. 배율 결정 없음. PlayMode 36/36 (2026-12-04). 음성 확인 포함 |

## 4.1 M2 진행 (Handover 4절 M2)

2026-12-04 제시한 8단계 분할안: 1 WorldState·IdAllocator·ChangeSet → 2 GameClock·SimulationCoordinator → 3 Command·Event Scheduler → 4 Session/Loop·능력 선택 정의 → 5 AB_009 → 6 죽음·재시작·지식 계승 → 7 Save/Load → 8 AB_001/007 기술 실험 착수. 2단계 이후의 범위와 미결정은 각 단계 시작 전에 다시 확인한다.

| 단계 | 상태 | 근거 |
|---|---|---|
| 1. `RuntimeWorldState`, Entity ID 범위, `IdAllocator`, `WorldChangeSet` 원자적 commit, 물건 store 흡수 | 완료 (86dc204) | ADR-577. EditMode 64/64, PlayMode 36/36, headless 3/3 (2026-12-04, 원래 프로젝트 batchmode). 음성 확인 포함 |
| 2. `GameTime`/`GameDuration`, `GameClock`(예산·heartbeat·pause token), `SimulationCoordinator`(유일한 commit 경로), commit 시각 | 완료 (05e3d70) | ADR-578. EditMode 75/75, PlayMode 38/38, headless 3/3 (2026-12-04, Editor가 열려 있어 scratchpad 사본 batchmode). UNITY_T010 Passed. 음성 확인 포함 |
| 3a. Command 큐·receipt·중복 방지, Phase 0~7 골격(phase 1 물리, phase 2 Command), 세계 이벤트 전달, 물건 줍기·놓기와 물리 정지 위치의 Command 전환 | 완료 (267a3f5) | ADR-579. EditMode 87/87, PlayMode 38/38, headless 4/4 (2026-12-05, scratchpad 사본 batchmode). 음성 확인 포함 |
| 3b. Event Scheduler(세계 store, min-heap·ScheduleVersion, 예약·연기·취소·완료, occurrence key), phase 4, heartbeat 사이 정확한 이벤트 경계와 `ProcessingTime`, 예외 모아 던지기, frame pass는 외부 Command만 | 완료 (267a3f5) | ADR-580. EditMode 101/101, PlayMode 38/38, headless 5/5 (2026-12-05, scratchpad 사본 batchmode). 음성 확인 포함 |
| 4a. `SessionRuntime`·`LoopRuntime`, `LoopDefinition`·`SessionDefinition`·`ContentVersion`, `InitialWorldBuilder`(정의에서 새로 만들고 검증 뒤 활성화), 초기 이벤트 정의 형식, `GameClock` hold, phase 0 `ILifecycleWork`, Actor 검사, Bootstrap이 테스트 정의로 Loop 001 시작 | 완료 (469de43) | ADR-581. EditMode 121/121, PlayMode 39/39, headless 6/6 (2026-12-05, scratchpad 사본 batchmode). LOOP_T001/T003/T010 Passed. 음성 확인 포함 |
| 4b. `AbilityDefinition`·선택 store·operation, `Ability.Select` Command(선택 물건 EntityId), `AbilitySelectionService`(hold, phase 0 초기 효과 틀, NoEffectDefined), `MainScenarioContent`(주인공 1, AB_001~009 = 101~109) | 완료 (469de43) | ADR-582. 같은 실행. LOOP_T004~T007 Passed. 음성 확인 포함 |
| 5a. 물건 질량(`ItemMass`, 1회 선언), `AbilityActivation` store, `TelekinesisOperations`(점유와 분리된 조작, 8 m·5 kg·1개 잠정), `TelekinesisService`, F 키 `PlayerTelekinesis`, `PreselectedTestOnly` 테스트 방, 20 kg 상자 | 자동 테스트 완료 (8257de9), 조작감 NotRun | ADR-583. EditMode 136/136, PlayMode 44/44, headless 7/7 (2026-12-05, scratchpad 사본 batchmode). UNITY_T035 Passed. 음성 확인 포함 |
| 5b. AB_009 초기 효과(연필꽂이 109 1회 들어 올리기), `PhysicalEffectRequest` store·operation, `PhysicalEffectService`, `PhysicalEffectApplier` | 완료 (8257de9) | ADR-584. 같은 실행. 음성 확인 포함. 시작 방 씬에서의 확인은 씬이 생긴 뒤 |
| 6a. Health(사망 기록), 회차 종료(`TerminationContext`, 사망 우선), `Loop.Restart`·`Debug.Death`·`Test.FatalAccident`, 종료 뒤 정지, `Close()` 격리, `AdvanceToNextLoop` 전환(실패 시 같은 TransitionId 재시도), `LoopArchiveRecord` | 자동 테스트 완료 (0d1129a) | ADR-585. EditMode 155/155, PlayMode 47/47, headless 8/8 (2026-12-06, scratchpad 사본 batchmode). 음성 확인 포함. 저장·복구는 7단계 |
| 6b. 주인공 지식 store, `PersistentKnowledgeStore` 투영·병합(회차별 출처 보존), 새 회차 읽기 전용 계승 | 자동 테스트 완료 (0d1129a) | ADR-586. 같은 실행. 음성 확인 포함. 실제 지식 획득은 M3 |
| 6c. `CompositionRoot` 회차별 서비스, 전환 뒤 binding 초기화·씬 재로드, F9·F10/Y/N `PlayerLoopControls` | 자동 테스트 완료 (0d1129a), 직접 플레이 NotRun | ADR-587. 같은 실행. 음성 확인 포함 |
| 7a. 세션 전체 스냅샷 DTO, Domain 복원·검증, 안정 경계, 불러오면 ExecutionGeneration +1, payload codec, Newtonsoft strict JSON(Infrastructure만) | 자동 테스트 완료 (9389824) | ADR-588. EditMode 208/208, PlayMode 50/50, headless 9/9 (2026-12-06, scratchpad 사본 batchmode). 음성 확인 포함 |
| 7b. 세대 파일 저장소(Staging → manifest·SHA-256 → COMMIT → Generations → HEAD 교체, 이전 3세대), HEAD 손상 복구(후퇴 없음), 형식·스키마 버전 거부, fault injection | 자동 테스트 완료 (9389824), 전원 차단 NotRun | ADR-589. 같은 실행. 음성 확인 포함 |
| 7c·7d. 전환 저장 A·C와 같은 TransitionId 재개, F5·F8 `DebugSaveControls`, 불러오기 뒤 세션 교체·씬 재로드·물건 정지 위치 재수화 | 자동 테스트 완료 (9389824), 직접 플레이 NotRun | ADR-590. 같은 실행. 음성 확인 포함 |
| 8a. AB_007 기술 실험: `PredictionSandbox`(스냅샷 복사 세계, 같은 규칙의 별도 `LoopRuntime`, horizon 10분·경계 1,300 잠정), `PredictionResult`(출처·가정·상태·사망/회차 종료 관찰, Freshness) | 자동 테스트 완료 (6edebef) | ADR-591. EditMode 217/217, PlayMode 55/55, headless 10/10 (2026-12-06, scratchpad 사본 batchmode). 음성 확인 포함 |
| 8b. AB_001 기술 실험: 단일 physics scene에서 물체 하나의 정지(kinematic)·0.25 감속, PlayMode 측정(테스트 어셈블리 전용) | 실험 완료 (6edebef) | ADR-592. 같은 실행. 정지는 동작, 접촉이 있는 감속은 충격량 불일치 |

## 4.2 M3 진행 (Handover 4절 M3)

2026-12-07 제시한 단계안: 1 NPC 기본 일과 → 2 지식·정보 전달 → 3 판단·기억·관계 → 4 실제 화분 사고 → 5 인과 연결 → 6 플레이 장면 → 7 정식 사건 → 8 통합 검증. 사용자 "ㅇㅇ 구현해"로 1단계 범위와 세계 저장 스키마 v2 전환을 승인했다. 2단계 이후 상세 범위·미결정은 각 단계 시작 전에 확인한다.

| 단계 | 상태 | 근거 |
|---|---|---|
| 1. 테스트 NPC 2명, 순수 C# 고정 일과·논리 이동/활동, phase 1 완료·phase 5 결정과 Command, 파일 저장/복원·사망/rollback·회차/세대 격리·예측 | 자동 검증 완료 (43452b5) | ADR-593. EditMode 244/244, PlayMode 55/55, headless 36/36. 새 `NpcRoutineTests` 26개는 EditMode와 headless에서 같은 소스. 음성 확인 5종 |
| 2. 실제 자기 도착 관찰·명시적 주장, 출처 graph, 관찰자 조회, 메시지 전송/전달/읽기, 저장·계승·예측 | 자동 검증 완료 (43452b5) | ADR-594. EditMode 287/287, PlayMode 최종 55/55, headless 76/76. 새 `KnowledgeFlowTests` 40개 공유. 음성 확인 8종. 최초 PlayMode 이동 실패와 재검증 이력은 ADR |
| 3. 자기 지식·수신함 기반 utility, 자율 정보 협력 목표·자동 읽기/응답·보류, 경험 기억·방향별 신뢰, cooldown/commitment, 저장·회차·예측 | 자동 검증 완료 (43452b5) | ADR-595. EditMode 326/326, PlayMode 55/55(첫 실행), headless 114/114. 새 `NpcSocialTests` 38개 공유. 음성 확인 8종 |
| 4. 실제 화분 낙하·접촉 기반 비치명적 부상과 일과 중단 | 자동 검증 완료 (43452b5) | ADR-596. EditMode 377/377, PlayMode 63/63(첫 전체 실행), headless 164/164. 새 공유 테스트 50개, 실제 물리 PlayMode 8개, 음성 확인 9종 |
| 5. 치료·일정·약속·정보 전달의 인과 연결 | 자동 검증 완료 (43452b5) | ADR-597. EditMode 448/448, PlayMode 65/65, headless 234/234. 새 공유 테스트 40개(+기존 trace 30개 headless 링크), 실제 물리 PlayMode 2개, 음성 확인 10종. 세계 v6/세션 v2 |
| 6. 전용 플레이 장면(`M3_CausalChain`), 장면별 시작 정의·배율 1, F3 overlay·Console 로그, 실제 장면 PlayMode | 자동 검증 완료 (8017c4e). 직접 플레이 NotRun | ADR-598. EditMode 463/463, PlayMode 71/71(재실행, 첫 실행 기존 UNITY_T010 1개 간헐 실패), headless 238/238. 새 테스트 21개, 음성 확인 |
| 7. 조건부 예정 사건(참여자·전제/취소 조건·window·만료, 평가 기록·trace, 세계 v7)과 정식 정의 테이블(NPC_0nn → nn, EVT_002~010 Unauthored) | 자동 검증 완료 (974f897) | ADR-599. EditMode 500/500, PlayMode 71/71, headless 274/274. 새 공유 테스트 36개, 음성 확인 headless 10종·Unity 1종 |
| 8. 목격 규칙(거리·가림막)·구조 신뢰 +5·세계 v8, 개입 3종 × 목격 배치 4종 통합 행렬, 무관 행동·저장/로드·예측, 장면 구경꾼·벽 | 자동 검증 완료 (d6ed530). 직접 플레이 NotRun | ADR-600. EditMode 552/552, PlayMode 72/72, headless 325/325. 새 테스트 52개, 음성 확인 headless 11종·Unity 1종 |

- `NpcRoutineTestContent`·`NpcSocialTestContent`·`FallingPotTestContent`는 테스트에서 명시적으로 고르는 정의이다. Bootstrap·M1 방에는 NPC/화분을 붙이지 않았다. 6단계부터 `M3_CausalChain` 장면에서 Play하면 `CausalChainPlayContent`로 시작한다(ADR-598). Bootstrap 장면·M1 방은 그대로 테스트 방이다. 실제 Rigidbody 낙하·NPC collider·염력 개입은 PlayMode fixture이며 전용 플레이 장면·NavMesh·목격·정식 EVT는 후속이다.
- 현재 세계 저장 스키마 v10, 세션 스키마 v2, simulation/file format v1이다(ADR-603, 사용자 승인). 이전 세계 v1~v9·세션 v1은 Unsupported이며 마이그레이션하지 않는다. 실제 사용자 저장은 수정하지 않았다.
- `ConditionalEventTestContent`도 테스트에서 명시적으로 고르는 정의이다. `MainScenarioCast`·`MainScenarioEvents`는 데이터만이며 메인 회차의 Actor·일정에 넣지 않았다(ADR-599).
- `WitnessTestContent`도 테스트에서 명시적으로 고르는 정의이다. 목격 반경 15 m·눈 1.6 m·몸 1.0 m·구조 신뢰 +5와 벽 배치는 잠정 fixture 값이다(ADR-600).
- 현재 일과는 유한한 순서 목록이며 반복·일과 override·자원 경합은 없다. 좌표·지속시간은 fixture 값이며 정식 보행 속도 결정이 아니다.

## 4.3 M4 진행 (Handover 4절 M4)

2026-12-09 제시한 단계안(ADR-601): 1 시작 방·능력 선택 → 2 플레이어 위치의 세계 상태화 → 3 지역 2곳 이상과 streaming → 4 HUD·노트 → 5 테스트용 미스터리(정식 ID와 분리) → 6 최소 도시 활동 → 7 테스트 엔딩·Day 3 이후 계속 → 8 통합 검증·사람 플레이테스트. 사용자 "권장안대로 진행"으로 1단계, "구현해"로 ADR-602의 2단계 상세 범위·저장 정책을 승인했다. 3단계는 "권장 범위와 저장 정책으로 구현"으로 ADR-603 상세 범위를 승인했다. 4단계는 ADR-604 범위·세션 v3 정책을 승인했다("네, 승인했어요"로 확인). 5~7단계의 범위와 저장 정책은 ADR-605~607에 각각 승인 이력과 함께 기록했다. 8단계는 2026-12-14 사용자 “ㅇㅇ 이 범위로 진행해”로 [ADR-608](ADR/ADR-608.md)의 두 회차 통합 검증과 직접 플레이 기록표 범위를 승인했다.

| 단계 | 상태 | 근거 |
|---|---|---|
| 1. Bootstrap → 정식 정의 + `StartRoom` 장면, 07:00 hold 중 E로 능력 선택(AB_009만 가능, 8개 "미구현"), 선택 물건 임시 질량, UI Toolkit 안내, Build 목록 0 Bootstrap·1 StartRoom | 자동 검증 완료 (8f77c1a). 직접 플레이 NotRun | ADR-601. EditMode 561/561, PlayMode 74/74, headless 330/330. 새 테스트 10개(+사례 변경), 음성 확인 headless 4종·Unity 2종 |
| 2. 플레이어 위치·자세의 세계 상태와 저장·복원 | 자동 검증 완료 (8f77c1a). 직접 플레이 NotRun | ADR-602 Validated. EditMode 608/608, PlayMode 82/82, headless 373/373. 새 공유 43개·원본 장면 3개·PlayMode 8개, 음성 확인 headless 9종·Unity 2종. 세계 v9/세션 v2 |
| 3. 시작 방↔테스트 골목 Additive Streaming·물건 상태 보존 | 자동 검증 완료 (8f77c1a). 직접 플레이 NotRun | ADR-603. EditMode 647/647, PlayMode 90/90, headless 411/411. 새 공유 38개·실제 장면 8개, 음성 확인 headless 10종·Unity 3종. 세계 v10/세션 v2·Main v4 |
| 4. HUD·현재/과거 정보 노트·Session 개인 메모·노트 일시정지 | 자동 검증 완료 (8f77c1a). 직접 플레이 NotRun | ADR-604 Validated. EditMode 691/691, PlayMode 98/98(PastFuture 96 + Input System 2), headless 454/454. 새 공유 JournalTests 43개·실제 PlayMode 8개, 음성 확인 headless 7종·Unity 3종(테스트 공백 2개 보강). 세션 v3·세계 v10 |
| 5. 테스트용 미스터리(TestFixture 주민·쪽지): R 읽기·E 대화·목격, 노트 증거 상태·가설, 골목 NPC view | 자동 검증 완료 (2fc3521). 직접 플레이 NotRun | ADR-605 Validated. EditMode 717/717, PlayMode 100/100, headless 478/478. 새 공유 TestMysteryTests 24개·PlayMode 2개, 음성 확인 headless 10종(테스트 공백 2개 보강). 세계 v11/세션 v4·Main v5 |
| 6. 최소 도시 활동: 골목 테스트 가게, 점원·행인, 돈 원장, E로 근무·구매 | 자동 검증 완료 (069e352). 직접 플레이 NotRun | ADR-606 Validated. EditMode 734/734, PlayMode 101/101, headless 494/494. 새 공유 TestShopTests 16개·PlayMode 1개, 음성 확인 headless 12종(테스트 공백 1개 보강). 세계 v12/세션 v4·Main v6 |
| 7. 테스트 엔딩·Day 3 이후 계속: Day 2 19:00 골목 지점 테스트 사고, 테스트 엔딩 기록 2종(세션 유지·노트 "기록" 탭), 점원 Day 1~7 매일 근무·하루 급여 1회, F4 개발용 빠른 진행 | 자동 검증 완료 (c574af1). 직접 플레이 NotRun | ADR-607 Validated. EditMode 758/758, PlayMode 103/103(첫 실행 102/103: 기존 `SceneRebind_UsesCurrentWorldPoseAndRejectsTheOldBinding` 1회 간헐 실패 StaleBinding 대신 InvalidPayload, 단독 8/8·전체 재실행 통과, 수정 안 함), headless 515/515. 새 공유 TestEndingTests 19개·TestShopTests 2개·CompositionRoot 1개·PlayMode 2개, 음성 확인 headless 15종(테스트 공백 1개 보강). 세계 v13/세션 v5·Main v7 |
| 8. 두 회차 통합 검증과 직접 플레이 | 자동 검증 완료 (1a2ac28). 사용자 만족 피드백 수신, QG_007 판단 보류 | [ADR-608](ADR/ADR-608.md) Validated. EditMode 767/767, PlayMode 105/105, headless 524/524. 새 공유 9개, PlayMode 2개. 격리 사본에서 headless 9종·Unity 3종의 결함 검출 후 복원. 2026-12-14 사용자 원문·확인 범위는 직접 플레이 기록표 |

M4의 기술 검증은 Main의 두 지역, 테스트용 주민·점원·행인 3명과 테스트 사고에 한정한다. 별도 M3 장면의 화분 사고는 Main과 연결되지 않는다. 서점·회사·신고·정식 사건·정식 엔딩은 검증 범위 밖이다. [직접 플레이 기록표](M4Playtest.md)에 사용자 만족 피드백 1건을 받았으며, 시간대별 관찰·재현 절차는 NotRun, QG_007은 판단 보류이다.

- 프롤로그·Loop 000은 M4에서 제외한다(2026-12-09 확정). 방 밖 지역·나머지 8개 능력·효과음/연출은 1단계 범위 밖이다.
- 임시 질량(g): 시계 300, 안경 30, 거울 2,000, 책 500, 모니터 4,000, 커튼 1,500, 종이 5, 선풍기 3,000, 연필꽂이 300. GDD 값이 아니다. 선택 거리 2.5 m·안내 4초·방 배치도 잠정이다.
- 한글은 OS 동적 글꼴(macOS Apple SD Gothic Neo, Windows Malgun Gothic 등)로 표시한다. batchmode에서는 화면 캡처가 되지 않아 글자가 실제로 보이는지는 확인하지 못했다(NotRun). 글꼴 에셋은 라이선스와 함께 이후 결정한다.
- 1단계는 세계 v8을 유지하고 정식 정의 ContentVersion 1 → 2로 바꿨다. 2단계는 세계 v9로 올렸고 MainScenarioContent·DevelopmentContent.TestRoomStartup·CausalChainPlayContent가 시작 자세를 선언하면서 각각 콘텐츠 v3이 됐다. 이전 세계 v1~v8은 변환 없이 거부한다.
- 초기/현재 pose는 Domain에, 실제 rig 관측·복원은 adapter/presentation에 둔다. 대기 관측은 binding별 최신 값으로 병합하며 idle은 세계 revision을 바꾸지 않는다. F5는 모든 Update 이동/시점 입력 뒤 LateUpdate에서 현재 rig checkpoint를 확정하고, F8은 몸 방향·시선·motor 속도를 함께 복원한다. 선택 hold 중 이동·든 물건/염력 유지·새 회차 초기화·오래된 callback 거부·예측 값 사본을 검증했다. 지역 전환·streaming은 3단계에서 구현했다.
- 3단계: Bootstrap/StartRoom/ResidentialLane/PersistentGameplay 직접 진입은 정식 정의로 시작한다. Main의 rig/light/UI는 PersistentGameplay 한 벌이며 환경은 Additive이다. 실제 물리가 필요한 물건은 pin하고, 정지 상태 확정 후 해제한다. 물건 view는 현재 세계 위치에서만 생성한다. F8/F9는 늦은 로드까지 정리하고 세계 기준으로 필요한 표현을 다시 만든다. 문턱 guard·오류 재시도 UI가 준비 전 진입을 막는다. Main 콘텐츠 v4·세계 v10이며 M1/M3 콘텐츠 v3과 기존 Single 흐름은 유지한다.

## 4.4 M5 진행 (Handover 4절 M5)

2026-12-14 사용자 지시로 M5 능력·추리 확장을 시작했다. [ADR-609](ADR/ADR-609.md)의 공개 API 추가·저장 버전 유지·테스트 범위를 제시한 뒤 사용자 “그다음 진행해”로 1단계를 승인받았다. 2026-12-15에는 실제 발동·초기 효과·UI 연결을 요청했고, 세계 v14·Main v8과 이전 세계 v1~v13 미지원 정책도 승인했다(ADR-610). 2026-12-16에는 예지 노트·저장·계승과 세션 v6/이전 세션 v1~v5 미지원 정책을 승인했다(ADR-611). 2026-12-16에는 AB_008 구현을 요청했다(ADR-612). 같은 날 AB_001의 범위와 세계 v16/이전 저장 미지원을 승인했다(ADR-613). 이어서 AB_002의 범위와 세계 v17/이전 저장 미지원을 승인했다(ADR-614). 2026-12-17에는 AB_004의 범위와 세계 v18/이전 저장 미지원을 승인했다(ADR-615). 이어서 AB_003의 범위와 세계 v19/이전 저장 미지원을 승인했다(ADR-616). 이어서 AB_006의 범위와 세계 v20/이전 저장 미지원을 승인했다(ADR-617). 현재 AB_001·AB_002·AB_003·AB_004·AB_006·AB_007·AB_008·AB_009를 플레이할 수 있으며 나머지 1개(AB_005)를 완료로 표시하지 않는다.

| 단계 | 상태 | 근거 |
|---|---|---|
| 1. AB_007 주인공 관찰 범위의 불변 예측 결과 API | 자동 검증 완료 (3bbc18f) | [ADR-609](ADR/ADR-609.md) Validated. 새 공유 24개·기존 예측 9개 headless 연결, EditMode 791/791·PlayMode 105/105·headless 557/557. 결함 주입 11종·3종 검출 후 복원. 세계 v13·세션 v5·Main v7·simulation module v2·file format v1 유지 |
| 2. AB_007 실제 선택·초기 효과·F 발동 이력·예지 UI | 자동 검증 완료 (3bbc18f) | [ADR-610](ADR/ADR-610.md) Validated. 새 공유 26개·PlayMode 4개·이전 세계 v13 거부 1개, 전체 EditMode 818/818·PlayMode 109/109·headless 583/583. 결함 주입 11종·3종 검출 후 복원. 세계 v14·Main v8, 세션 v5·simulation module v2·file format v1 유지 |

| 3. AB_007 예지 기록·메모/가설 출처·저장·회차 계승 | 자동 검증 완료 (3bbc18f) | [ADR-611](ADR/ADR-611.md) Validated. 새 공유 52개·PlayMode 2개·이전 세션 v5 거부 1개, 전체 EditMode 871/871·PlayMode 111/111·headless 635/635. 결함 주입 11종·3종 검출 후 복원. 세션 v6, 세계 v14·Main v8·simulation v2·file format v1 유지 |

| 4. AB_008 선풍기 초기 바람·F 돌풍·실제 물리/목격·저장·UI | 자동 검증 완료 (3bbc18f) | [ADR-612](ADR/ADR-612.md) Validated. 공유 52개·PlayMode 9개·이전 세계 v14 거부 1개, 전체 EditMode 924/924·PlayMode 120/120·headless 687/687. 결함 주입 12종·5종 검출 후 복원. 세계 v15·Main v9, 세션 v6·simulation v2·file format v1 유지 |

| 5. AB_001 시계 첫 효과·F 물체 정지/재개·목격·저장·UI | 자동 검증 완료 (3bbc18f) | [ADR-613](ADR/ADR-613.md) Validated. 공유 51개·PlayMode 11개·이전 세계 v15 거부 1개, 전체 EditMode 976/976·PlayMode 131/131·headless 738/738. 결함 주입 17종·7종 검출 후 복원. 세계 v16·Main v10, 세션 v6·simulation v2·file format v1 유지 |

| 6. AB_002 안경 첫 효과·F 투시·벽 너머 윤곽/목격·저장·UI | 자동 검증 완료 (36fbb4a) | [ADR-614](ADR/ADR-614.md) Validated. 공유 31개·PlayMode 4개·이전 세계 v16 거부 1개, 전체 EditMode 1008/1008·PlayMode 135/135·headless 769/769. 결함 주입 17종·8종 검출 후 복원. 세계 v17·Main v11, 세션 v6·simulation v2·file format v1 유지 |

| 7. AB_004 책 첫 기억·F로 NPC의 최근 경험 읽기·노트 구분·저장·UI | 자동 검증 완료 (146d308) | [ADR-615](ADR/ADR-615.md) Validated. 공유 31개·PlayMode 1개·이전 세계 v17 거부 1개, 전체 EditMode 1040/1040·PlayMode 136/136·headless 800/800. 결함 주입 19종·6종 검출 후 복원. 세계 v18·Main v12, 세션 v6·simulation v2·file format v1 유지 |

| 8. AB_003 거울 첫 잔상·F로 그 자리의 과거 보기·형상·노트 구분·저장·UI | 자동 검증 완료 (b3afeb7) | [ADR-616](ADR/ADR-616.md) Validated. 공유 28개·PlayMode 2개·이전 세계 v18 거부 1개, 전체 EditMode 1069/1069·PlayMode 138/138·headless 828/828. 결함 주입 19종·9종 검출 후 복원. 세계 v19·Main v13, 세션 v6·simulation v2·file format v1 유지 |
| 9. AB_006 커튼 첫 투명화·F로 켜고 끄기·발소리·혼자일 때의 행동·저장·UI | 자동 검증 완료 (c1227b5) | [ADR-617](ADR/ADR-617.md) Validated. 공유 33개·PlayMode 2개·이전 세계 v19 거부 1개, 전체 EditMode 1103/1103·PlayMode 140/140·headless 861/861. 결함 주입 23종·8종 검출 후 복원. 세계 v20·Main v14, 세션 v6·simulation v2·file format v1 유지 |
| 10. AB_005 모니터 첫 깜박임·F로 조명과 CCTV·E로 차단기·저장·UI | 자동 검증 완료 (a27284d) | [ADR-618](ADR/ADR-618.md) Validated. 공유 49개·PlayMode 2개·이전 세계 v20 거부 1개, 전체 EditMode 1157/1157·PlayMode 142/142·headless 910/910. 결함 주입 28종·10종 검출 후 복원. 세계 v21·Main v15, 세션 v6·simulation v2·file format v1 유지 |
| 11. 조사원에게 실제 자료 제출·증언 알리기·서로 다른 출처 2개로 입증·저장·UI | 자동 검증 완료 (d48d4c2) | [ADR-619](ADR/ADR-619.md) Validated. 공유 43개·PlayMode 2개·이전 세계 v21 거부 1개, 전체 EditMode 1201/1201·PlayMode 144/144·headless 953/953. 결함 주입 31종·11종 검출 후 복원. 세계 v22·Main v16, 세션 v6·simulation v2·file format v1 유지 |
| 12. 쪽지·기록장·메모 중 둘로 입증하는 대체 자료 | 자동 검증 완료 (6b939b6) | [ADR-620](ADR/ADR-620.md) Validated. 공유 12개·PlayMode 1개, 전체 EditMode 1213/1213·PlayMode 145/145·headless 965/965. 결함 주입 13종·3종 검출 후 복원. Main v17, 세계 v22·세션 v6·simulation v2·file format v1 유지 |
| 13. 노트의 추리 보드: 카드 비교·겹치는 출처 안내·가설 연결 | 자동 검증 완료 (5831bc3) | [ADR-621](ADR/ADR-621.md) Validated. 공유 14개·PlayMode 1개, 전체 EditMode 1227/1227·PlayMode 146/146·headless 979/979. 결함 주입 20종·11종 검출 후 복원. 저장 버전 변경 없음 |
| 14. Space 점프·모서리 처리·화면별 차단·공중 저장 | 자동 검증 완료 (7a17ba6) | [ADR-622](ADR/ADR-622.md) Validated. EditMode 6개·PlayMode 19개, 전체 EditMode 1233/1233·PlayMode 165/165·headless 979/979. 결함 주입 18종 중 17종 검출 후 복원. 저장 버전 변경 없음 |
| 15. CCTV 기록 카드: 녹화기 복사·읽기·제출·출처 판단 | 자동 검증 완료 (da81f1a) | [ADR-623](ADR/ADR-623.md) Validated. 공유 54개·PlayMode 2개, 전체 EditMode 1288/1288·PlayMode 167/167·headless 1033/1033. 결함 주입 28종·4종 검출 후 복원. 세계 v23·Main v18, 세션 v6·simulation v2·file format v1 유지 |
| 16. 전해 들은 증언: 정오부터 침묵·이웃에게 전달·출처 표시·판단 | 자동 검증 완료 (2c93c20) | [ADR-624](ADR/ADR-624.md) Validated. 공유 30개·PlayMode 1개, 전체 EditMode 1319/1319·PlayMode 168/168·headless 1063/1063. 결함 주입 27종·2종 검출 후 복원. 세계 v24·Main v19, 세션 v6·simulation v2·file format v1 유지 |
| 17. 9개 능력 공통 계약·능력 없이 푸는 조사 경로 | 자동 검증 완료 (7ba9dde) | [ADR-625](ADR/ADR-625.md) Validated. 공유 129개·PlayMode 2개, 전체 EditMode 1448/1448·PlayMode 170/170·headless 1192/1192. 결함 주입 headless 7종(1종은 보강 후 검출)·PlayMode 1종 검출 후 복원. 저장 버전 변경 없음 |
| 종료 판단 | 자동 검증 완료, 종료 보류 (직접 플레이 확인표 11개 NotRun·QG_007 판단 보류) | [ADR-626](ADR/ADR-626.md) Accepted. Handover M5 항목별 근거 표. 문서 결정만, 테스트 실행 없음 |

검증은 원본 Editor가 열려 있어 Unity를 `/private/tmp/pastfuture-m5-step1/engine` 사본에서 실행했다. 기준 EditMode 767/767·headless 524/524, 최종 세 검사는 exit 0·실패/건너뜀/inconclusive 0·C# 경고/오류 0이다. 로그는 `TestResults/m5-step1-{baseline-,}editmode.*`, `m5-step1-playmode.*`, headless `m5-step1-{baseline-headless,headless2}.trx`, 결함 주입 `TestResults/m5-step1-negative/`이다. 새 24개는 같은 소스를 Unity/headless에서 실행하며 Handover ID 없는 관찰 경계 검사와 의미가 맞는 LOOP_T050·SAVE_T019·T_015를 구분했다. Main 목격의 07:11:01 시각은 실제 진행 결과와 대조했다. 중간 컴파일 실패·NUnit 호환 처리·URP 사본 자동 갱신과 복원 근거는 ADR-609에 있다.

2단계 실제 발동/초기 효과/UI는 ADR-610, 3단계 별도 세션 예지 노트·메모/가설 출처·저장·계승은 ADR-611에 있다. 예측/미검증을 보존하고 실제 Knowledge/NPC 기억·관계·엔딩으로 편입하지 않는다. [직접 확인표](M5PrecognitionPlaytest.md)는 NotRun이다. 4단계 AB_008은 ADR-612와 [직접 확인표](M5AerokinesisPlaytest.md)를 따른다. 5단계 AB_001은 ADR-613과 [직접 확인표](M5TimeControlPlaytest.md)를 따른다. 6단계 AB_002는 ADR-614와 [직접 확인표](M5XRayVisionPlaytest.md)를 따른다. 7단계 AB_004는 ADR-615와 [직접 확인표](M5MemoryReadingPlaytest.md)를 따른다. 8단계 AB_003은 ADR-616과 [직접 확인표](M5RetrocognitionPlaytest.md)를 따른다. 9단계 AB_006은 ADR-617과 [직접 확인표](M5InvisibilityPlaytest.md)를 따른다. 다음 후보는 남은 장치 능력(AB_005)과 일반 조사 → 9개 능력 통합이다. 각 단계의 상세·호환성은 별도 제안하며 모두 승인된 것은 아니다. M4 QG_007과 이전 마일스톤의 직접 확인은 남아 있다.

## 4.5 M6 진행 (Handover 4절 M6)

2026-12-22 사용자가 M5를 종료 보류로 기록한 뒤(ADR-626) M6 단계안을 승인하고 1단계 구현을 지시했다. 단계안: 1 9구역 논리 골격·위치 조회 → 2 두 번째 구역 greybox와 걸어서 가는 연결·이동 부담 측정 → 3 시설(영업·출입·잠금 독립) → 4 NPC 독립 생활·LOD 인계 → 5 원장 일반화(계좌·정수 화폐·멱등 키·고용) → 6 테스트 범죄 1종(목격·신고·경찰 이동·구금·벌금) → 7 버스 1노선 → 8 부하 측정·통합 검증. 2~8단계는 각각 범위를 따로 제안하며 승인되지 않았다. 모든 단계는 테스트용 ID와 잠정값만 쓴다(16-11~13 원문 없음).

| 단계 | 상태 | 근거 |
|---|---|---|
| 1. 9개 구역 정의·Site·`LocationRef`·위치 → 구역 조회 | 자동 검증 완료 (e863a70) | [ADR-627](ADR/ADR-627.md) Validated. 공유 9개, 전체 EditMode 1457/1457·PlayMode 170/170·headless 1201/1201. 결함 주입 headless 9종(1종은 보강 후 검출) 검출 후 복원. 저장 버전 변경 없음 |
| 2. 05 항구 테스트 길·광장, Site 사이 걷는 경로, 3번째 streaming 지역·문 장벽 | 자동 검증 완료 (92f0cce). 직접 플레이 NotRun | [ADR-628](ADR/ADR-628.md) Validated. 공유 7개·PlayMode 4개(기존 검사 6개 갱신), 전체 EditMode 1464/1464·PlayMode 174/174·headless 1208/1208. 결함 주입 headless 10종(2종은 보강 후)·PlayMode 1종 검출 후 복원. 저장 버전 변경 없음 |
| 3. 시설: 영업·잠금·문 분리, 계산하는 출입 허가, 항구 테스트 창고·창고지기, 문 E 조작 | 자동 검증 완료 (33e00ac). 직접 플레이 NotRun | [ADR-629](ADR/ADR-629.md) Validated. 공유 11개·PlayMode 1개(기존 검사 갱신은 ADR 참조), 전체 EditMode 1476/1476·PlayMode 175/175·headless 1219/1219. 결함 주입 headless 12종 중 11종(F9 미검출, 중복 방어)·PlayMode 1종 검출 후 복원. 세계 v25·Main v20 |
| 4. NPC 경로 걷기·생활 정의(창고지기 출퇴근)·SLOD0/SLOD2 인계 | 자동 검증 완료 (6edcccd). 직접 플레이 NotRun | [ADR-630](ADR/ADR-630.md) Validated. 공유 7개·PlayMode 1개(기존 검사 갱신은 ADR 참조), 전체 EditMode 1484/1484·PlayMode 176/176·headless 1226/1226. 결함 주입 headless 12종·PlayMode 1종 검출 후 복원. 세계 v26·Main v21 |
| 5. 원장 일반화(계좌·거래·멱등 키)·상점 이전·창고지기 고용·근무 기록·급여 의무 | 자동 검증 완료 (2e50cdb). 직접 플레이 NotRun | [ADR-631](ADR/ADR-631.md) Validated. 공유 7개(기존 검사 갱신은 ADR 참조), 전체 EditMode 1492/1492·PlayMode 176/176·headless 1233/1233. 결함 주입 headless 11/12종(1종은 결과가 같은 변이)·PlayMode 1종 검출 후 복원. 세계 v27·Main v22 |
| 6. 무단 침입(실제 범죄)·창고지기 목격·지연 신고·테스트 순경 사건·출동 | 자동 검증 완료 (ae37eb5). 직접 플레이 NotRun | [ADR-632](ADR/ADR-632.md) Validated. 공유 10개·PlayMode 1개(기존 검사 갱신은 ADR 참조), 전체 EditMode 1503/1503·PlayMode 177/177·headless 1243/1243. 결함 주입 headless 12/12종·PlayMode 1종 검출 후 복원. 세계 v28·Main v23 |
| 7. 이름 지은 용의자 체포·유치실 연행·구금·벌금(원장)·석방 | 자동 검증 완료 (`dc52204`). 직접 플레이 NotRun | [ADR-633](ADR/ADR-633.md) Validated. EditMode 1514/1514·PlayMode 178/178·headless 1253/1253, 결함 주입 13종 검출. 세계 v29·Main v24 |
| 8. 버스 1노선(05 ↔ 01 테스트 정류장)·요금(원장)·탑승 중 이동·걷는 길 | 자동 검증 완료 (`b34a5a1`). 직접 플레이 NotRun | [ADR-634](ADR/ADR-634.md) Validated. 공유 15개·PlayMode 4개, EditMode 1530/1530·PlayMode 182/182(4묶음 합)·headless 1268/1268, 결함 주입 headless 14/15종·PlayMode 3종 검출. 세계 v30·Main v25 |
| 9. 부하 측정(논리·장기·화면)·한 회차 통합 검증 | 자동 검증·측정 완료 (`1b258a1`). Windows NotRun | [ADR-636](ADR/ADR-636.md) Validated. 공유 5개·Explicit 측정 5개, EditMode 1542/1542·PlayMode 186/186(3묶음 합)·headless 1273/1273, 결함 주입 12/12종 검출. 게임 코드·저장 버전 변경 없음 |

M6의 직접 플레이 항목은 1단계에 없다(새 화면·조작 없음). 2단계는 [항구 확인표](M6HarborPlaytest.md) 11개, 3단계는 [시설 확인표](M6FacilityPlaytest.md) 11개, 4단계는 [NPC 출퇴근 확인표](M6NpcCommutePlaytest.md) 9개, 5단계는 [원장·급여 확인표](M6PayrollPlaytest.md) 8개, 6단계는 [무단 침입·신고 확인표](M6CrimePlaytest.md) 9개, 7단계는 [체포·구금 확인표](M6CustodyPlaytest.md) 9개, 8단계는 [버스 확인표](M6BusPlaytest.md) 11개(모두 NotRun)다. M1~M5의 직접 확인과 QG_007은 계속 남아 있다.

M6 종료 판단(2026-12-23, [ADR-637](ADR/ADR-637.md)): 완료 기준의 자동 검증과 Mac 부하 측정은 완료, 직접 플레이 68개 항목이 NotRun이라 종료는 보류한다. 권장 확인 순서는 ADR-637에 있다.

M6 스크립트 플레이(2026-12-23, `f30f8b5`, 사용자 지시 “너가 알아서 다 테스트해봐”): 실제 Bootstrap 장면을 가상 키보드·마우스 입력만으로 진행해 확인표 7개를 확인했다. 68개 중 **66개 기능 확인**, 1개는 다른 항목으로 대신했고 1개(문 모양)는 사람 판단만 남았다. 사람의 직접 플레이는 여전히 NotRun이며, 체감 판단이 남은 항목은 13개다. 종료 보류는 그대로다. 근거 `TestResults/m6-scripted-play/`(Git 제외).

- 고침(버스 3번, 2026-12-24, [ADR-638](ADR/ADR-638.md)): 버스와 승객 시점이 60fps에서 3프레임마다 1프레임씩 멈추던 결함을 고쳤다. 30·60·144fps에서 멈춘 프레임 0, 오차 최대 0.1 mm. 수정 뒤 headless 1275/1275, EditMode 1544/1544, PlayMode 187/187(3묶음과 재실행의 합).
- 고침(버스 11번, 2026-12-24, [ADR-639](ADR/ADR-639.md)): 염력으로 가까이 띄운 물건이 버스를 가려 E가 줍기로 처리되던 것을 고쳤다. 이제 “염력을 놓아야 버스에 탈 수 있습니다.”가 나온다. headless 1275/1275, EditMode 1544/1544, PlayMode 188/188(4묶음과 재실행의 합). 첫 실행에서 `SaveLoadPlayModeTests` 1건이 간헐 실패했다(버스와 무관, 원인 판단은 ADR-639, 미수정).
- 같은 커밋에서 전체 자동 테스트를 다시 실행했다: headless 1273/1273, EditMode 1542/1542, PlayMode 186 통과·실패 0·건너뜀 5(Explicit 측정). `c9f0aee` 뒤 전체 재실행 NotRun은 이것으로 해소됐다.

- M6 후속(2026-12-24, [ADR-640](ADR/ADR-640.md), b0029b7): 급여 확인을 색인으로 바꿨고(고용 5,000명 08시대 p50 23.5 → 1.2 ms), 장면 로딩 시간에 기대던 PlayMode 검사 5곳을 고쳤다. headless 1282/1282, EditMode 1551/1551, PlayMode 188/188(4묶음과 재실행의 합).

## 4.6 M7 진행 (Handover 4절 M7)

2026-12-24 사용자가 “내가 판단해야하는건 너가 알아서 판단해줘”라고 위임했다. 체감 확인과 겹치지 않는 데이터 단계부터 시작했다. 2단계는 사용자가 문장을 확정하고 “추천하는대로 진행”이라고 해 구현했다. 3단계는 도시 배치를 확정하고 3-1(ADR-643), 3-2(ADR-644), 3-3(ADR-645), 3-4(ADR-646)를 구현했다. 4단계는 [ADR-647](ADR/ADR-647.md)의 4-1만 승인받아 구현했다. 4-2([ADR-648](ADR/ADR-648.md))도 승인받아 구현했다. 4-3([ADR-649](ADR/ADR-649.md))도 승인받아 구현했다. 4-4([ADR-650](ADR/ADR-650.md))도 승인받아 구현했다. 5단계는 [ADR-651](ADR/ADR-651.md)의 5-1만 승인받아 구현했다. 5-2는 [ADR-652](ADR/ADR-652.md)의 5-2-1만 승인받아 구현했다. 5-2-2([ADR-653](ADR/ADR-653.md))도 승인받아 구현했다. 5-2-3([ADR-654](ADR/ADR-654.md))도 승인받아 구현했다. 5-3부터는 승인 전이다.

| 단계 | 상태 | 근거 |
|---|---|---|
| 1. 정식 증거 E_001~035·미스터리 M_001~007·입증 주장 4개·END_001~012 표 | 자동 검증 완료 (b0029b7) | [ADR-641](ADR/ADR-641.md) Validated. 공유 6개, GDD 원문 표와 직접 비교. 게임·저장 변경 없음 |
| 2. 시작 방의 휴대폰(E_001~003)과 수첩(E_004) | 자동 검증 완료 (6d0a088). 직접 플레이 NotRun ([확인표](M7StartRoomRecordsPlaytest.md)) | [ADR-642](ADR/ADR-642.md) Validated. headless 1297/1297, EditMode 1566/1566, PlayMode 189/189(4묶음의 합), 결함 주입 8/8종. 현재 저장은 세계 v30·세션 v6·Main v26 |
| 3. NPC의 장소와 일과 | 도시 배치 확정. 3-1(02 서쪽 주택가·01, 인물 4명) 구현, Main v27. 3-2(03·08·북쪽 골목, 가게 3곳과 주인 3명) 구현, Main v28 (d70c35e). headless 1311·EditMode 1580·PlayMode 197 통과, 결함 주입 10/10. 3-3(04·06, 인물 2명) 구현, Main v29 (7c91160). headless 1318·EditMode 1587 통과, PlayMode 201(첫 실행 200/201, 실패한 묶음 재실행 30/30), 결함 주입 12/12. 3-4(05 동쪽·07·09, 인물 2명) 구현, Main v30. headless 1325·EditMode 1594 통과, PlayMode 206(첫 실행 204/206, 실패한 묶음 재실행 통과), 결함 주입 12/12. 넷 다 직접 플레이 NotRun | [ADR-643](ADR/ADR-643.md), [ADR-644](ADR/ADR-644.md), [ADR-645](ADR/ADR-645.md), [ADR-646](ADR/ADR-646.md) |
| 4-1. 정식 사건 EVT_003·004·005·007, 한재욱과 기자의 일과 | 자동 검증 완료 (beab7a0). 직접 플레이 NotRun ([확인표](M7FormalMeetingsPlaytest.md)) | [ADR-647](ADR/ADR-647.md). headless 1339/1339, EditMode 1608/1608, PlayMode 209/209, 결함 주입 14/14 |
| 4-2. 윤해원, EVT_006·008과 연락 시도 | 자동 검증 완료 (a65f565). 직접 플레이 NotRun ([확인표](M7FormalMeetingsPlaytest.md) 12번) | [ADR-648](ADR/ADR-648.md). headless 1353/1353, EditMode 1622/1622, PlayMode 210/210, 결함 주입 16/16. 당시 저장은 세계 v30·세션 v6·Main v32 |
| 4-3. 박진수, EVT_010 예정 사고, END_001 | 자동 검증 완료 (59ee66a). 직접 플레이 NotRun ([확인표](M7PlannedAccidentPlaytest.md)) | [ADR-649](ADR/ADR-649.md). headless 1370/1370, EditMode 1638/1638(+새 검사 1), PlayMode 첫 실행 214/220 뒤 실패 묶음 재실행 통과, 결함 주입 21/21. 당시 저장은 세계 v30·세션 v6·Main v33 |
| 4-4. 기록보관소, E_010·E_023, EVT_009 자료 소실 | 자동 검증 완료 (a771e02). 직접 플레이 NotRun ([확인표](M7LostRecordsPlaytest.md)) | [ADR-650](ADR/ADR-650.md). headless 1387/1387, EditMode 1651/1651(+새 검사 1), PlayMode 222/223(실패 1개는 이전부터 있던 간헐 실패), 결함 주입 26개 검출. 당시 저장은 세계 v31·세션 v6·Main v34 |
| 5-1. 최은주·장현우·정미숙과의 대화, E_007·E_009, 첫 단서 사슬 | 자동 검증 완료 (8a22c50). 직접 플레이 NotRun ([확인표](M7FirstCluesPlaytest.md)) | [ADR-651](ADR/ADR-651.md). headless 1406/1406, EditMode 1672/1672, PlayMode 224/226(실패 2개는 간헐 실패, ADR 참조), 결함 주입 18종 검출. 저장은 세계 v32·세션 v6·Main v35 |
| 5-2-1. 보호시설·산장, E_008·012·015·017·021, 백태산의 증언 | 자동 검증 완료 (f5ce931). 직접 플레이 NotRun ([확인표](M7MountainCluesPlaytest.md)) | [ADR-652](ADR/ADR-652.md). headless 1418/1418, EditMode 1684/1684, PlayMode 227/228(기존 간헐 실패 1, ADR 참조), 결함 주입 12종 검출. 저장은 세계 v32·세션 v6·Main v36 |
| 5-2-2. 병원 기록실·정미숙의 집, E_011·013·016·025, 정미숙·강태석의 대답 | 자동 검증 완료 (c735af9). 직접 플레이 NotRun ([확인표](M7OldCaseCluesPlaytest.md)) | [ADR-653](ADR/ADR-653.md). headless 1435/1435, EditMode 1701/1701, PlayMode 229/232(실패 3개는 이번 변경과 무관, ADR 참조), 결함 주입 15종 검출. 저장은 세계 v32·세션 v6·Main v37 |
| 5-2-3. 저택의 거실, E_018·019·020·022, 백서진·백도현의 대답 | 자동 검증 완료 (3a0e7ed). 직접 플레이 NotRun ([확인표](M7FamilyBusinessPlaytest.md)) | [ADR-654](ADR/ADR-654.md). headless 1448/1448, EditMode 1714/1714, PlayMode 234/235(기존 간헐 실패 1, ADR 참조), 결함 주입 15종 검출. 현재 저장은 세계 v32·세션 v6·Main v38 |

## 5. 커밋 이력

| 커밋 | 내용 |
|---|---|
| 1237ee3 | Unity 6.3 LTS URP 초기 프로젝트, `.gitignore`, `.gitattributes` |
| c1692be | 템플릿 예제와 미사용 패키지 정리 (ADR-567) |
| af4dd26 | 계층별 asmdef 골격과 경계 테스트 (ADR-563, ADR-568) |
| 5458754 | Handover 원본 사본, 개발 규칙, 현황, ADR-563~568 |
| a73aa29 | Bootstrap 씬, LifetimeScope, CompositionRoot, Build 씬 목록 스크립트 (ADR-569) |
| 7284c85 | ADR-569, Manual DI 규칙, M0 현황 |
| ccd2f5a | VS Code 작업 공간 설정, IDE/.NET SDK 기록 |
| a450feb | 순수 .NET headless smoke (ADR-570) |
| 1d4e294 | ADR-570, headless 실행 규칙, M0 현황 |
| 7646731 | Windows Mono Development Build 메서드 (ADR-571) |
| 90882ec | ADR-571, Windows 빌드 규칙, M0 현황 |
| c19ebf3 | M1: PlayMode 테스트 어셈블리, UNITY_T003/T008 (ADR-565) |
| 9282b9e | M1: 1인칭 이동·카메라·입력, 테스트 방 생성기와 씬 (ADR-572) |
| fc3ce9c | M0 종료, ADR-572, M1 1·2단계 기록 |
| ab66634 | rig 입력 활성 상태를 직접 관리 (커서 잠금 의존 제거) |
| 15c6b8c | 입력 연결 PlayMode 테스트 (`InputTestFixture`, manifest `testables`) |
| 2f9952d | 입력 테스트·rig 수정·Editor 확인 기록 |
| ab46999 | rig가 입력 에셋 복사본을 사용 (공유 에셋 상태 잔존 수정) |
| 010a2f5 | M1: EntityId, 연결 등록부, EntityView·SceneEntityBinder (ADR-573) |
| ce7d575 | ADR-573, M1 3단계 기록 |
| 1b8f728 | Editor 전용 GameBootstrapper 자동 생성 (ADR-574) |
| b44ee53 | M1: 물건 줍기·놓기 (Domain 배치 저장소, 처리기, ItemView, E 입력) (ADR-574) |
| d43cf5c | ADR-574, M1 4단계 기록 |
| a39d928 | M1: 물리 결과 제출 (WorldPosition, 멈춘 위치, PhysicsObservationProcessor, Reporter) (ADR-575) |
| f18acfb | ADR-575, M1 5단계 기록 |
| 51fed08 | M1: 시간 배율 측정 PlayMode 테스트 (ADR-576) |
| b8146cf | ADR-576, M1 6단계 기록 |
| 86dc204 | M2 1단계: RuntimeWorldState, Entity ID 범위, IdAllocator, WorldChangeSet (ADR-577) |
| f8cbf98 | ADR-577, M2 1단계 기록 |
| 05e3d70 | M2 2단계: GameTime, GameClock, SimulationCoordinator (ADR-578) |
| 2e6ea77 | ADR-578, M2 2단계 기록 |
| 267a3f5 | M2 3단계: Command 처리 경로·Phase 골격·세계 이벤트 전달, Event Scheduler와 정확한 이벤트 경계 (ADR-579, ADR-580) |
| 4ac8f3c | ADR-579·580, M2 3단계 기록 |
| 469de43 | M2 4단계: Session/Loop 골격, 초기 세계, 선택 중 시간 hold, Actor 검사, 능력 선택과 초기 효과 틀 (ADR-581, ADR-582) |
| f448bb7 | ADR-581·582, M2 4단계 기록 |
| 8257de9 | M2 5단계: 염력(AB_009) 발동과 물건 질량, 점유와 분리된 조작, AB_009 초기 효과와 1회성 물리 효과 요청 (ADR-583, ADR-584) |
| 84f143b | ADR-583·584, M2 5단계 기록 |
| 0d1129a | M2 6단계: 사망·자발적 재시작, 회차 전환과 이전 회차 격리, 지식 계승, 회차별 서비스와 F9·F10 키 (ADR-585, ADR-586, ADR-587) |
| fecf3f8 | ADR-585·586·587, M2 6단계 기록 |
| 9389824 | M2 7단계: 세션 전체 스냅샷 저장·불러오기, 세대 파일 저장소와 HEAD 복구, 형식 버전 거부, 전환 저장 A·C, F5·F8 키 (ADR-588, ADR-589, ADR-590) |
| d089b00 | ADR-588·589·590, M2 7단계 기록 |
| 6edebef | M2 8단계: AB_007 예측 sandbox, AB_001 물체별 정지·감속 PlayMode 실험 (ADR-591, ADR-592) |
| 1f10a4c | ADR-591·592, M2 8단계 기록 |
| 43452b5 | M3 1~5단계: NPC 일과, 지식·정보 전달, 판단·기억·관계, 실제 화분 사고, 치료·일정·약속·정보 전달 인과 연결, 세계 v6 (ADR-593~597) |
| 82dd653 | ADR-593~597, M3 1~5단계 기록과 커밋 이력 |
| 8017c4e | M3 6단계: 인과 흐름 전용 플레이 장면 `M3_CausalChain`, 장면별 시작 정의·배율 1, F3 개발용 overlay (ADR-598) |
| 8aebaef | ADR-598, M3 6단계 기록과 커밋 이력 |
| 974f897 | M3 7단계: 조건부 예정 사건(참여자·전제/취소 조건·window·만료, 평가 기록·trace), 세계 v7, NPC_0nn 고정 ID·EVT_002~010 원문 행(Unauthored) (ADR-599) |
| 0591d82 | ADR-599, M3 7단계 기록과 커밋 이력 |
| d6ed530 | M3 8단계: 목격 규칙(거리·가림막)·낙하/부상/염력 자극, 구조 신뢰 +5, 세계 v8, 통합 행렬, 장면 구경꾼·벽 (ADR-600) |
| 2edd331 | ADR-600, M3 8단계 기록과 커밋 이력 |
| 8f77c1a | M4 1단계: 시작 방 `StartRoom`, 능력 선택 UI, Bootstrap 정식 정의 전환, 선택 물건 임시 질량 (ADR-601) |
| 8f77c1a | M4 2단계: 플레이어 위치·자세/속도 세계 기록, 현재 프레임 저장 checkpoint·rig 복원, 세계 v9·콘텐츠 v3 (ADR-602) |
| 8f77c1a | M4 3단계: 시작 방↔테스트 골목 Additive Streaming, 지속 rig/UI·물건 공간/물리 상태, 실패 재시도·세대 차단, 세계 v10·Main v4 (ADR-603) |
| 8f77c1a | M4 4단계: HUD, J 노트(현재/과거 정보·개인 메모), Session journal 단일 writer, 노트 논리/물리/입력 일시정지, 세션 v3 (ADR-604) |
| 2fc3521 | M4 5단계: 테스트 미스터리(TestFixture 주민·쪽지), R 읽기·E 대화·목격, 조사 출처 검증, 노트 증거 상태·가설, 골목 NPC view, 세계 v11·세션 v4·Main v5 (ADR-605) |
| 069e352 | M4 6단계: 테스트 가게, 점원·행인, 원 단위 돈 원장, E 근무·구매, 세계 v12·Main v6 (ADR-606) |
| 56b3126 | ADR-606, M4 6단계 기록과 커밋 이력 |
| c574af1 | M4 7단계: 테스트 사고·엔딩 기록, 매일 근무, F4 빠른 진행, 세계 v13·세션 v5·Main v7 (ADR-607) |
| 8696c33 | ADR-607, M4 7단계 기록과 커밋 이력 |
| 1a2ac28 | M4 8단계: 두 회차 통합 테스트, 전환 저장 복구, 기억·가설과 Day 3 생활 검증 (ADR-608) |
| 3bbc18f | M5 1~5단계: AB_007 예지·예지 노트, AB_008 바람 조작, AB_001 시간 조작, 세계 v16·세션 v6·Main v10 (ADR-609~613) |
| f8f0916 | ADR-609~613, M5 1~5단계 기록과 직접 확인표 |
| 36fbb4a | M5 6단계: AB_002 투시, 벽 너머 윤곽과 목격, 세계 v17·Main v11 (ADR-614) |
| 0ef8fbb | ADR-614, M5 6단계 기록과 직접 확인표 |
| 146d308 | M5 7단계: AB_004 기억 탐색, 노트의 “타인의 기억” 구분, 세계 v18·Main v12 (ADR-615) |
| 02c01f7 | ADR-615, M5 7단계 기록과 직접 확인표 |
| b3afeb7 | M5 8단계: AB_003 과거 관찰, 잔상 형상과 노트의 “과거의 잔상” 구분, 세계 v19·Main v13 (ADR-616) |
| aa648f2 | ADR-616, M5 8단계 기록과 직접 확인표 |
| 4d13d11 | AB_002 투시 윤곽의 정점 색 누락 수정, 전체 EditMode 1069/1069·PlayMode 138/138·headless 828/828 (ADR-616 후속) |
| 3509db5 | 투시 윤곽 수정 기록 |
| c1227b5 | M5 9단계: AB_006 투명화, 발소리와 혼자일 때의 행동, 세계 v20·Main v14 (ADR-617) |
| aa5cd9b | ADR-617, M5 9단계 기록과 직접 확인표 |
| d1d882a | 시선 각도 360 반올림 수정 (ADR-617 후속) |
| 012b6cb | `UNITY_T029`의 물리 대기 추가, PlayMode 전체 4회 140/140·EditMode 1107/1107 (ADR-617 후속) |
| 5484d82 | 시선 각도와 `UNITY_T029` 수정 기록 |
| a27284d | M5 10단계: AB_005 전자기기 제어, 조명·CCTV·차단기 상태, 세계 v21·Main v15 (ADR-618) |
| 9d01335 | ADR-618, M5 10단계 기록과 직접 확인표 |
| d48d4c2 | M5 11단계: 자료 제출과 입증, 테스트 조사원·점원의 기록장, 세계 v22·Main v16 (ADR-619) |
| 54c4d52 | ADR-619, M5 11단계 기록과 직접 확인표 |
| 6b939b6 | M5 12단계: 대체 자료(테스트 행인의 메모), Main v17 (ADR-620) |
| 1bf36c4 | ADR-620, M5 12단계 기록과 직접 확인표 |
| 5831bc3 | M5 13단계: 노트의 추리 보드, 저장 버전 변경 없음 (ADR-621) |
| 275f29b | ADR-621, M5 13단계 기록과 직접 확인표 |
| 7a17ba6 | M5 14단계: Space 점프, 저장 버전 변경 없음 (ADR-622) |
| e536dac | ADR-622, M5 14단계 기록과 직접 확인표 |
| da81f1a | M5 15단계: CCTV 기록 카드와 녹화기, 세계 v23·Main v18 (ADR-623) |
| ca67178 | ADR-623, M5 15단계 기록과 직접 확인표 |
| 2c93c20 | M5 16단계: 전해 들은 증언(이웃에게 전달), 세계 v24·Main v19 (ADR-624) |
| 6bef62c | ADR-624, M5 16단계 기록과 직접 확인표 |
| 7ba9dde | M5 17단계: 9개 능력 공통 계약과 능력 없이 푸는 조사 경로 검사, 저장 버전 변경 없음 (ADR-625) |
| af52179 | ADR-625, M5 17단계 기록과 직접 확인표 |
| 31994a9 | ADR-626, M5 종료 판단(자동 검증 완료·직접 플레이 전까지 종료 보류) |
| e863a70 | M6 1단계: GDD 7.3의 9구역 정의, 02의 시작 방·골목 Site, 계산으로 얻는 `LocationRef`와 위치 조회, 저장 버전 변경 없음 (ADR-627) |
| bd0ca9f | M6 1단계 문서: ADR-627, M6 단계안, 1단계 테스트·결함 주입 근거, DevelopmentRules 7.49 |
| 92f0cce | M6 2단계: 골목 남쪽 문, 05 항구 테스트 길·광장, Site portal과 최단 걷는 경로, 3번째 streaming 지역·문마다 장벽, 저장 버전 변경 없음 (ADR-628) |
| 75069a7 | M6 2단계 문서: ADR-628, 2단계 테스트·결함 주입 근거, 항구 확인표, DevelopmentRules 7.50 |
| 33e00ac | M6 3단계: 시설의 영업·잠금·문 분리와 계산하는 출입 허가, 항구 테스트 창고·창고지기, 문 E 조작, 세계 v25·Main v20 (ADR-629) |
| 50b01f3 | M6 3단계 문서: ADR-629, 3단계 테스트·결함 주입 근거, 시설 확인표, DevelopmentRules 7.51 |
| 6edcccd | M6 4단계: NPC가 도시 경로(portal)로 걷기, 생활 정의에서 일과 생성(창고지기 출퇴근), SLOD0/SLOD2 인계, 세계 v26·Main v21 (ADR-630) |
| 8da9601 | M6 4단계 문서: ADR-630, 4단계 테스트·결함 주입 근거, NPC 출퇴근 확인표, DevelopmentRules 7.52 |
| 2e50cdb | M6 5단계: 계좌·거래·멱등 키 원장, 테스트 상점 이전, 창고지기 고용·근무 기록·급여 의무, 세계 v27·Main v22 (ADR-631) |
| 2133855 | M6 5단계 문서: ADR-631, 5단계 테스트·결함 주입 근거, 원장·급여 확인표, DevelopmentRules 7.53 |
| ae37eb5 | M6 6단계: 무단 침입(실제 범죄)·창고지기 목격·10분 지연 신고·테스트 순경 사건·출동, 세계 v28·Main v23 (ADR-632) |
| 5af2992 | M6 6단계 문서: ADR-632, 6단계 테스트·결함 주입 근거, 무단 침입·신고 확인표, DevelopmentRules 7.54 |
| dc52204 | M6 7단계: 이름 지은 용의자 체포·유치실 연행·구금·벌금(원장)·석방, 세계 v29·Main v24 (ADR-633) |
| 0116329 | M6 7단계 문서: ADR-633, 7단계 테스트·결함 주입 근거, 체포·구금 확인표, DevelopmentRules 7.55 |
| b34a5a1 | M6 8단계: 버스 1노선(05 ↔ 01 테스트 정류장), 요금·탑승·좌석 이동, 걷는 길, 세계 v30·Main v25 (ADR-634) |
| 1bddece | PlayerMotor 튕김 수정: 겹침에서 밀려난 이동을 속도로 이어받지 않음, 반복 걷기·먼 곳 걷기 검사 (ADR-635) |
| 1b258a1 | M6 9단계: 한 회차 통합 검사, 부하용 도시, 논리·장기 실행 측정 도구, Player 화면 측정(Explicit). 게임 코드 변경 없음 (ADR-636) |
| 4509f46 | 버스 끊김 수정: 화면의 버스를 이 프레임의 게임 시각으로 시각표에서 계산, 회귀 검사 3개 (ADR-638) |
| 85ee968 | 버스 앞 염력 안내 수정: 염력으로 띄운 물건은 버스를 가리는 것으로 보지 않음, 회귀 검사 1개 (ADR-639) |
| b0029b7 | M7 1단계 정식 콘텐츠 표(ADR-641), 급여 확인 색인과 장면 로딩을 기다리는 PlayMode 검사 수정(ADR-640) |
| 6d0a088 | M7 2단계: 시작 방의 휴대폰(E_001~003)과 수첩(E_004), 한 물건에 기록 여러 개, 능력 선택 전 읽기, Main v26 (ADR-642) |
| c4eb9d1 | M7 3-1: 02 서쪽 주택가와 01 대로, 인물 4명의 일과, Main v27 (ADR-643) |
| d70c35e | M7 3-2: 구시가지·해안·북쪽 골목, 가게 3곳과 주인 3명, Main v28 (ADR-644) |
| 7c91160 | M7 3-3: 의료 구역과 백림 가문 거주지역, 백정헌·백서진의 일과, 날마다 다른 일과, Main v29 (ADR-645) |
| a0cf6fa | M7 3-4: 항구 본사·북쪽 산악·도시 외곽, 백태산·백도현의 일과, Main v30 (ADR-646), 버스 저장 검사 수정 (ADR-645) |
| beab7a0 | M7 4-1: 정식 사건 EVT_003·004·005·007, 한재욱과 기자의 일과, Main v31 (ADR-647) |
| a65f565 | M7 4-2: 윤해원, EVT_006·008과 연락 시도, Main v32 (ADR-648) |
| 59ee66a | M7 4-3: 박진수, EVT_010 예정 사고, END_001, Main v33 (ADR-649) |
| a771e02 | M7 4-4: 기록보관소, E_010·E_023, EVT_009 자료 소실, 세계 v31·Main v34 (ADR-650) |
| 1fcd5d7 | ADR-650, M7 4-4 기록과 직접 확인표 |
| 8a22c50 | M7 5-1: 세 가게 주인과의 대화, E_007·E_009, 세계 v32·Main v35 (ADR-651) |
| c87a8be | ADR-651, M7 5-1 기록과 직접 확인표 |
| f5ce931 | M7 5-2-1: 보호시설·산장, 백태산의 증언, 자료 5개, Main v36 (ADR-652) |
| bcfc1f7 | ADR-652, M7 5-2-1 기록과 직접 확인표 |
| c735af9 | M7 5-2-2: 병원 기록실·정미숙의 집, 강태석과 정미숙의 대답, 자료 4개, 주제 최대 8개, Main v37 (ADR-653) |
| 205a761 | ADR-653, M7 5-2-2 기록과 직접 확인표 |
| 3a0e7ed | M7 5-2-3: 저택의 거실, 백서진과 백도현의 대답, 자료 4개, Main v38 (ADR-654) |

## 6. 이번 단계에서 정한 사항

ADR-563~571 ([ADR/README.md](ADR/README.md)).

## 7. 미결정 / 다음 작업

- M6 다음: 단계안의 개발·측정은 9단계(ADR-636)로 끝났다. 종료 판단은 [ADR-637](ADR/ADR-637.md)에 “보류”로 기록했다. 스크립트 플레이로 기능은 확인했고(4.5절), 남은 것은 사람의 체감 확인 13개 항목이다. 그 뒤 다시 판단한다. ADR-636 “찾은 문제” 가운데 PlayMode 검사의 Player 컴파일은 고쳤다(Mac Player 빌드 확인, Windows NotRun). 급여 확인 속도와 검사의 간헐 실패는 [ADR-640](ADR/ADR-640.md)에서 고쳤다. 불러오기 시간은 지금 크기에서 문제가 아니라 두었다. 재판·수감·추격은 정해지지 않았다. 기존 골목 NPC의 화면 속도(2.1~5.5 m/s)를 1.4 m/s로 늦출지는 직접 플레이에서 본 뒤 정한다(ADR-640에서 그대로 두기로 함).
- M7 다음: 2단계(ADR-642)의 직접 플레이 결과를 받는다. 3-1(ADR-643)의 직접 플레이 결과도 받는다([확인표](M7WestCityPlaytest.md)). 3-2([ADR-644](ADR/ADR-644.md))의 직접 플레이 결과도 받는다([확인표](M7OldTownCoastPlaytest.md)). 3-3([ADR-645](ADR/ADR-645.md))도 같다([확인표](M7MedicalEstatePlaytest.md)). 3-4([ADR-646](ADR/ADR-646.md))도 같다([확인표](M7OuterCityPlaytest.md)). `UNITY_T010`이 한 번 간헐 실패했고 원인은 확인하지 못했다(ADR-646). 부하가 크면 실패하던 `BusPlayModeTests.F5F8OnTheRoad…`는 저장한 순간의 위치와 비교하도록 고쳤다(ADR-645 근거 절). 4-1([ADR-647](ADR/ADR-647.md))의 직접 플레이 결과도 받는다([확인표](M7FormalMeetingsPlaytest.md)). 4-2([ADR-648](ADR/ADR-648.md))는 같은 확인표의 12번이다. 4-3([ADR-649](ADR/ADR-649.md), 박진수와 예정 사고)의 직접 플레이 결과도 받는다([확인표](M7PlannedAccidentPlaytest.md)). 4-4([ADR-650](ADR/ADR-650.md), 자료 소실)의 직접 플레이 결과도 받는다([확인표](M7LostRecordsPlaytest.md)). `VerticalSlicePlayModeTests.Afterimage_WaitsInTheNotebook…`이 이전 커밋에서도 여러 복제본을 함께 돌리면 절반 가까이 실패한다. 원인은 확인하지 않았다(ADR-650). 5-1([ADR-651](ADR/ADR-651.md), 첫 단서)의 직접 플레이 결과도 받는다([확인표](M7FirstCluesPlaytest.md)). 5-2-1([ADR-652](ADR/ADR-652.md), 산)도 같다([확인표](M7MountainCluesPlaytest.md)). 5-2-2([ADR-653](ADR/ADR-653.md), 기록과 수사)도 같다([확인표](M7OldCaseCluesPlaytest.md)). 5-2-3([ADR-654](ADR/ADR-654.md), 가문의 사업)도 같다([확인표](M7FamilyBusinessPlaytest.md)). 5-3(해원과 한재욱)은 범위안과 승인이 먼저다. `BusPlayModeTests.ArrivalWhereLoadingFailed…`가 전체 실행에서 가끔 실패한다. 원인은 확인하지 않았다(ADR-651).
- `PlayerMotor` 튕김(M1부터, ADR-634 “찾은 기존 결함”): 아주 짧은 프레임에서 턱에 닿으면 뒤로 튕겼다. [ADR-635](ADR/ADR-635.md)에서 고쳤고 자동 검증을 마쳤다(1bddece). 직접 플레이한 조작감은 NotRun이다.
- M5 다음 개발: 9개 능력(ADR-618)에 이어 [ADR-619](ADR/ADR-619.md) 11단계 자료 제출과 입증(d48d4c2), [ADR-620](ADR/ADR-620.md) 12단계 대체 자료(6b939b6), [ADR-621](ADR/ADR-621.md) 13단계 추리 보드(5831bc3), [ADR-622](ADR/ADR-622.md) 14단계 점프(7a17ba6), [ADR-623](ADR/ADR-623.md) 15단계 CCTV 기록 카드(da81f1a), [ADR-624](ADR/ADR-624.md) 16단계 전해 들은 증언(2c93c20)까지 구현했고, [ADR-625](ADR/ADR-625.md) 17단계(7ba9dde)에서 9개 능력 공통 계약과 9개 선택 × 3경로의 능력 미사용 입증을 검사로 확인했다(cost·cooldown·interrupt는 Blocked). [점프 확인표](M5JumpPlaytest.md)·[추리 보드 확인표](M5InvestigationBoardPlaytest.md)·[자료 제출 확인표](M5EvidenceSubmissionPlaytest.md)·[전자기기 확인표](M5TechnokinesisPlaytest.md)·[투명화 확인표](M5InvisibilityPlaytest.md)·[과거 관찰 확인표](M5RetrocognitionPlaytest.md)·[기억 탐색 확인표](M5MemoryReadingPlaytest.md)·[투시 확인표](M5XRayVisionPlaytest.md)·[시간 조작 확인표](M5TimeControlPlaytest.md)·[바람 직접 확인표](M5AerokinesisPlaytest.md)와 [예지 확인표](M5PrecognitionPlaytest.md)의 조작감·한글 표시 결과를 반영한다. [ADR-626](ADR/ADR-626.md)에 따라 M5는 자동 검증 완료·종료 보류이며, 위 확인표의 직접 플레이 결과를 받아 고칠 점을 범위 승인 후 반영한 뒤 종료를 다시 판단한다. 07:33 전 주민 사망 회차의 대체 경로는 만들지 않았다(필요하면 새 ADR 제안). M6 범위는 정하지 않았고, 직접 플레이 결과를 먼저 받는 것을 권장한다. 현재 저장은 세계 v27·세션 v6·Main v22이며(ADR-631) Main v21 이하·이전 세계 v1~v26·세션 v1~v5는 미지원이다.
- M4 8단계 직접 확인(사용자): 2026-12-14 “점프가 안되네 근데 만족스러워”라는 만족 피드백을 받았다. [기록표](M4Playtest.md)의 첫 5·15·30분 관찰과 개별 재현 결과는 미확인이다. 사고 지점이나 단서를 알려 준 재현 결과는 자발적인 선택과 구분한다. 사망 후 새로 시도한 행동, 이전 기록을 활용한 이유, 생존 뒤 스스로 정한 목표를 기록한다. QG_007은 판단 보류이며 참가 규모와 합격률은 미정이다. M4 종료와 후속 범위는 나머지 결과 확인 뒤 결정한다.
- M4 8단계의 게임 코드와 저장 형식은 7단계(c574af1, [ADR-607](ADR/ADR-607.md))와 같다. 당시 세계 v13·세션 v5·Main v7이었다. 정식 EVT_010·END_001~012·수면/시간 건너뛰기·신고·서점·회사는 아직 없다.
- M4 7단계 직접 확인(사용자): Bootstrap Play → 연필꽂이 선택 → F4(시계 1,200배, Day 2 18:55에 자동 정지, Console `[PastFuture.Debug]` 로그) → (가) 골목 남쪽 끝 (0, -32) 근처 반경 3 m 안에 서서 19:00 → 사망·회차 002가 시작 방에서 시작, J 노트 "기록" 탭에 "테스트 사고로 사망 · 회차 001 · Day 2 19:00" / (나) 지점 밖(방 등)에서 19:00 → HUD "기록: 테스트 사고 시각을 살아서 넘김", 회차 유지, Day 3 07:05 이후 점원 출근·다시 근무 가능. F4 중 J·F5를 누르면 원래 배율로 돌아오는지.
- M4 6단계 직접 확인(사용자): Bootstrap Play → 연필꽂이 선택 → 07:05 이후 골목 서쪽 카운터 → 간식 조준 E(돈 부족 안내) → 점원 조준 E(근무 시작, 가게 앞에 머물기, 20배에서 약 30초) → 잔액 11,000원 → 간식 E(구매) → E(줍기) → F5/F8 유지 → F9 후 잔액 1,000원.
- M4 5단계 직접 확인(사용자): Bootstrap Play → 연필꽂이 선택 → 골목으로 나가 벤치 쪽 쪽지 조준 시 `[R] 읽기` → R로 쪽지 내용 안내 → 07:10 이후 벤치의 테스트 주민 보기 → 07:31 이후 집 앞에서 `[E] 말 걸기` → J 노트에 자료(소지 여부)·세 정보·새 가설(2~4개 연결, 상태 선택) → F5/F8 후 유지 → F9 후 쪽지가 제자리·정보는 "이전 회차"로만 남는지. 골목 지역 해제에 따른 NPC view 제거는 현 배치에서 일어나지 않아 NotRun.
- M4 4단계 직접 확인(사용자): Bootstrap Play → HUD에 `Day 1 07:00 · 회차 001`·능력 선택 전 → J로 노트(시계·물리 정지, 이동/E/F/F5 무반응) → 개인 메모 작성·적용/취소/미적용 닫기 선택 → Esc로 닫기 → 연필꽂이 선택 후 물건을 조준해 E/F 안내 → 염력 중 J로 정지·재개 → F5/F8로 메모 복원 → F9 후 이전 회차 메모 유지. 한글 표시와 IME 조합 입력(편집 중 J가 문자로 들어가는지) 확인.
- M4 2단계 직접 확인(사용자): StartRoom에서 선택 전 이동/시점 변경 → F5 → 다른 곳으로 이동 → F8로 저장 위치·시선 복원 및 07:00 hold 유지 → 염력 선택 후 이동하며 F5/F8, F9로 새 회차 시작 자세와 재선택 확인. 일반 물건 회전·CharacterController 접촉 캐시는 저장하지 않는다.
- M4 3단계 직접 확인(사용자): Bootstrap Play → 선택 전 출구 차단 → 연필꽂이 선택 → 남쪽 문으로 골목 왕복(방에서 16 m 이상 멀어지면 방 해제) → 물건을 들거나 염력으로 이동 → 골목 F5/F8로 위치·운반/염력 유지 → F9로 시작 방·재선택. 실제 한글/오류 버튼 클릭·Windows·차량·NPC streaming 재생성·장시간 성능/누수는 NotRun이다. 세 Scene·Build 목록은 생성기로만 고친다.

- M4 1단계(ADR-601) 자동 검증 완료(8f77c1a). 직접 확인(사용자): Editor에서 `Assets/PastFuture/Scenes/Bootstrap.unity`를 열고 Play → `StartRoom`이 열림, 화면 아래 한글 안내가 깨지지 않음, 시계가 07:00에 멈춤 → 책 등 다른 물건을 보면 "미구현" 표시·E를 눌러도 선택·줍기 안 됨 → 책상 위 연필꽂이를 보고 E → "능력: 염력 (연필꽂이)", 연필꽂이가 한 번 들림, 시간이 흐름 → F로 염력, E로 물건 줍기 → F9로 Loop 002에서 다시 선택. UI framework(Handover 3절 P2)는 UI Toolkit으로 정했다.

- M3 6단계(ADR-598) 자동 검증 완료(8017c4e). 직접 확인(사용자): Editor에서 `Assets/PastFuture/Scenes/Test/M3_CausalChain.unity`를 열고 Play → 07:00:30 전에 F로 화분을 잡아 옮기기/그대로 두기, F3 overlay와 `[PastFuture.Debug]` Console 로그, 약 4분 뒤 약속 결과(성립/불발), F5·F8, F9. PlayMode 첫 실행에서 기존 `UNITY_T010` 1회 간헐 실패(원인 미확인, 단독·재실행 통과, 수정 안 함).
- M3 7단계(ADR-599) 자동 검증 완료(974f897). 정식 EVT_002~010은 원문 행만 있고(Unauthored) 장소·조건·효과·EVT_010 사고(M4)는 미작성이다. NPC_002~016은 ID만 예약했다.
- M3 8단계(ADR-600) 자동 검증 완료(d6ed530). 직접 확인(사용자): `M3_CausalChain`에서 Play → 스폰에 선 채 07:00:30 낙하 중 F로 화분을 잡기 → F3 overlay에 `Seen AnomalousMotion … NPC_Bystander(+actor)`와 `Rescue seen by …: trust … 55`, 송신자·수신자는 플레이어를 보지 못함. 벽 오른쪽 (2,0,2) 근처에서 하면 송신자·수신자만 본다.
- M3 완료 기준 대조(Handover 4절): 실제 화분 사고·일정/약속/정보 변경(4·5단계), 비개입·개입·목격 여부·무관 행동(8단계 행렬), 저장/로드 일치(각 단계·8단계 11 시점) 모두 자동 검증됐다. M3는 6·8단계 직접 플레이 확인 전까지 닫지 않는다. 소문·신고·시선 방향·소리·일반 긴급 행동·정식 사건 효과·NPC_002~016 일과는 아직 없으며 이후 상세는 임의로 확정하지 않는다. 기본 Bootstrap은 그대로다.
- M3 1단계 저장 호환성 결정(2026-12-07 사용자 승인): 세계 v1 → v2, v1 Unsupported, 마이그레이션 없음. `NoCommands` 예측 가정은 NPC 일과 실행에 맞춰 `NoPlayerCommands`로 바뀌었다. 2단계는 추가 승인으로 세계 v3·세션 v2가 됐다(ADR-594). 3단계에서 세계 v4(ADR-595), 4단계 추가 승인으로 세계 v5(ADR-596), 5단계 승인(ADR-597)으로 세계 v6, 7단계 승인(ADR-599)으로 세계 v7, 8단계 승인(ADR-600)으로 세계 v8이 됐다. M4 2단계 승인(ADR-602)으로 세계 v9, 3단계 승인(ADR-603)으로 현재 세계 v10이며 세션 v2는 유지한다. 세계 v1~v9는 Unsupported, 마이그레이션 없음.

- 이월: 실제 Windows 장비에서 빌드 실행 확인 (UNITY_T049). Windows 장비 없음 (2026-11-26). 장비를 확보하면 M1 이후 어느 시점에든 실행한다
- M1 1~6단계의 자동 검증은 끝났다. M1 완료 기준 중 "조작 자연스러움"은 사람이 직접 플레이해야 하므로 M1은 아직 닫지 않는다. 다음 작업: M1_TestRoom 직접 플레이로 조작감과 E 줍기·놓기 확인 (사용자)
  - 2026-12-04 사용자 허락으로 Claude가 computer-use로 직접 플레이를 시도했다. 백그라운드 키 입력, 전체 화면 제어의 W 누르기·마우스 이동 모두 게임에 들어가지 않았다(Unity Input System이 합성 입력을 받지 않음, ADR-572의 2026-11-26 관찰과 같음). 결과 NotRun. 사용자 지시에 따라 M2는 계속 진행
- 20배에서 게임 시계로 본 걷기 속도는 0.54 km/h. 도보로 5 km를 건너면 게임 시간 9.3시간 (ADR-576, 계산값). 교통수단, 시간 건너뛰기 이동, 맵 면적, 배율 중 무엇으로 맞출지 미정 (Handover 15-11). 대화·추리 시간과 체감은 해당 시스템이 생긴 뒤 측정
- 화분의 추가 관측 경로 FallingHazardObservation에 session/loop/execution generation·확정 게임 시각·release event 원인을 연결했다(ADR-596). 일반 M1 PhysicsObservation 필드 확대와 플레이어(CharacterController) 충돌 관측은 아직 없다. 60 m/s 단일 화분 fixture만 확인하며 범용 고속 충돌(UNITY_T015) 완료는 주장하지 않는다.
- Entity ID 범위 결정 (2026-12-04, ADR-577): ContentFixed 1~899,999, TestFixture 900,000~999,999, Dynamic 1,000,000~. 콘텐츠 ID 문자열과 고정 EntityId를 잇는 정의 테이블은 콘텐츠 정의가 생길 때 만든다
- M2 3단계 범위 (2026-12-05 사용자 승인 "권장안대로 진행"): 3a Command·receipt·Phase 골격·이벤트 전달(ADR-579), 3b Event Scheduler와 정확한 이벤트 경계(ADR-580). 둘 다 완료(267a3f5). Time Skip·`RequestedTargetTime`, ActionInstance, `ExecutionGeneration`, RNG stream, receipt 크기 제한은 3단계에서 뺐다
- 3단계 이후 남은 것 (ADR-577~580): Actor 존재 검사·회차/세대 검사(4·6단계), ContentVersion, 직접 `Commit` 경로 축소(초기 세계가 물건을 만들 때), 회차 시작 시각(07:00:00.000)에 걸린 초기 이벤트 처리 방식과 GDD EVT_001~010을 일정 store에 올리는 정의 테이블(4단계), 이벤트 조건 평가·Trigger 종류·대체·만료·반복·Effect key(이후), 한 heartbeat 안의 정확한 경계 수 상한(실행 예산 ADR-045와 함께). 물건은 아직 씬이 등록한다(`RegisterWorldItem`)
  - 2026-12-05 4단계에서 처리: Actor 존재 검사(제출·처리 시), ContentVersion, 초기 이벤트 처리 방식(EVT_001은 회차 lifecycle이 대신하고 정의 이벤트는 07:00 뒤만 허용), 정의 테이블 형식. 회차/세대 검사는 6단계
- M2 4단계 범위 (2026-12-05 사용자 승인 "권장안대로 진행"): 선택 중 hold(Command는 07:00에 처리), 미래만 규칙 유지, 정의 테이블 형식과 `Test.` 이벤트만(EVT_002~010은 M3), 고정 ID 주인공 1·선택 물건 101~109, Bootstrap은 테스트 정의(선택 없음, TestFixture)로 Loop 001, 테스트 방 플레이어는 900001 Actor, `RegisterWorldItem` 유지, 프롤로그·Loop 000 제외. 4a(ADR-581)·4b(ADR-582) 완료(469de43)
- 4단계 이후 남은 것 (ADR-581·582):
  - 처리 시점의 Actor 재검사는 코드가 있지만 테스트하지 못했다(아직 Entity를 지우는 operation이 없음). Entity 제거가 생길 때 테스트한다
  - Bootstrap은 테스트 정의로 시작한다. 시작 방 씬과 선택 UI(선택 물건 101~109의 view, 선택 Command 입력)가 생기면 `MainScenarioContent`로 바꾼다
  - 2026-12-09 M4 1단계에서 처리: Bootstrap → 정식 정의 + `StartRoom`(ADR-601)
  - GDD EVT_002~010을 정의 테이블에 올리는 것은 M3. 9개 능력의 실제 초기 효과는 없음(NoEffectDefined). AB_009 초기 효과와 잠정 수치는 5단계 시작 전에 확인
  - `CompositionRoot`의 `World`·`Simulation`과 줍기·물리 서비스는 Loop 001에 묶여 있다. 회차가 바뀔 때 다시 만드는 구조는 6단계
  - 2026-12-06 6단계에서 처리: 회차별 서비스 구성(ADR-587), 회차/세대 범위의 이전 회차 거부(`LoopNotActive`, ADR-585)
  - `RegisterWorldItem`(씬이 물건을 등록하는 직접 commit 경로)은 그대로 둔다. 초기 세계가 씬 물건까지 만들 때 줄인다
  - 선택 store 저장과 불러온 뒤 초기 효과를 다시 실행하지 않음(LOOP_T008·T009)은 7단계
  - 2026-12-06 7단계에서 처리: LOOP_T008·T009 (ADR-588)
  - `DevelopmentContent.TestRoomPlayer`(900001)는 `M1TestSceneBuilder.PlayerEntityId`와 같은 값을 따로 적는다. 테스트(`Bootstrapper_StartsLoop001…`)가 둘이 맞는지 확인한다
  - 2026-12-05 5단계에서 처리: AB_009 초기 효과(ADR-584). 테스트 방은 `NotOfferedTestOnly` 대신 `PreselectedTestOnly`(AB_009)로 시작한다
- M2 5단계 범위 (2026-12-05 사용자 승인 "권장안대로 진행"): 5a 발동(ADR-583)·5b 초기 효과(ADR-584). 잠정 수치 8 m·5 kg·1개, 비용·쿨다운·지속 없음(사용 횟수만), 질량은 Domain에 1회 선언, 조작 ≠ 점유, 줍기가 조작 종료, 속도로 끌기·중력 끔·충돌 켬, F 키, 테스트 방 `PreselectedTestOnly`, 20 kg 상자, 씬 재로드 뒤 유지, 연필꽂이 자체 1회 들어 올리기(새 콘텐츠 ID 없음). 비용·쿨다운, NPC 목격, 피해, 9개 능력 계약 테스트, 시작 방 씬·UI는 범위 밖
- 5단계 이후 남은 것 (ADR-583·584):
  - 직접 확인(사용자): `M1_TestRoom`에서 F로 상자(1.5 kg)·컵 잡기와 놓기, 20 kg 상자 거부, 끌 때의 조작감. 잠정값(8 m, 5 kg, adapter 0.5 m·25 step·최소 1.2 m, gain 8·최대 6 m/s, 들어 올리기 2.5 m/s)은 조작감 확인 때 조정
  - 시작 방 선택 물건 101~109에 질량이 없다. 시작 방 씬이 생길 때 선언한다. 그 전까지 시작 방 물건은 염력 대상이 아니다(`ItemMassUnknown`). 연필꽂이 들어 올리기 요청은 view가 생길 때까지 기다린다
  - 물리 효과 보고가 거부되면(binding 교체) 다시 적용되어 두 번 들릴 수 있다. 시작 방에서 다시 본다
  - 2026-12-09 M4 1단계에서 처리: 101~109 질량을 콘텐츠 정의가 선언(ADR-601). 시작 방 PlayMode에서 Loop 001·002 모두 연필꽂이 들어 올리기가 한 번 적용됨을 확인했다. binding 교체 중 보고 거부 사례는 따로 만들지 않았다
  - 조작 중 위치는 세계에 기록되지 않는다(놓고 정지했을 때만). NPC 목격·염력 연출(떨림·소리)·비용·쿨다운은 이후
  - PlayMode 테스트 순서 의존: `AutoBootstrapTests`(Bootstrap namespace)는 활성 씬이 러너의 `InitTestScene`이라고 가정한다. 알파벳순으로 앞에 오는 fixture(예: `PlayMode.Abilities`)가 씬을 바꾸면 실패한다. 염력 PlayMode 테스트는 `PlayMode.Items`에 두어 피했다. `AutoBootstrapTests` 수정 여부는 사용자 결정
- M2 6단계 범위 (2026-12-05 사용자 승인 "권장안대로 진행"): 사망 원인은 Debug 사망 Command와 `Test.` 사고 이벤트(실제 Day 2 19:00 사고는 M3), Health는 생존/사망·원인·시각만, 사망 우선, 재시작 확인·취소는 Presentation, 메모리 안 전환(복구는 7단계), (Session, Loop, ExecutionGeneration) 격리, 주인공 지식·회차별 출처 계승(`Test.` key만), F9·F10/Y/N(Console 로그, UI 없음). 6a(ADR-585)·6b(ADR-586)·6c(ADR-587) 자동 테스트 완료(0d1129a)
- 6단계 이후 남은 것 (ADR-585~587):
  - 직접 확인(사용자): `M1_TestRoom`에서 F9로 Loop 002가 되고 방이 다시 열리는지, F10 → Y/N, Console 로그. 사용자 Editor에서의 컴파일 확인
  - 저장·복구(7단계): 전환 중 종료 시 같은 TransitionId 복구, 같은 회차 불러오기의 새 ExecutionGeneration, session 계승 지식·archive 저장
  - 2026-12-06 7단계에서 처리: 위 저장·복구(ADR-588~590)
  - 전환이 계속 실패하면 Bootstrap이 매 프레임 재시도하고 LogError를 남긴다. 재시도 제한과 안내는 7단계
  - LOOP_T055 원래 범위(메모리·참조 누수 측정)는 NotRun. 이번에는 handler·구독·hold·대기 Command만 셌다
  - 실제 사고(EVT, M3), 피해·부상·의식 불명, 영구 이탈, 엔딩·Milestone·LifeArchive, 노트·지도·관계도 계승, 사망 연출은 없음
  - `KnowledgeChannel` 4개 값은 잠정(원문에 목록 없음). claim/provenance/temporal scope/verification 필드는 M3
  - 실제 빌드에서 Build 목록 밖 씬은 회차 전환 뒤 다시 불러올 수 없다(LogError). 시작 방 씬은 Build 목록에 넣는다
- M2 7단계 범위 (2026-12-06 사용자 승인 "권장안대로 진행"): 전체 스냅샷(Delta 없음), 안정 경계에서만 저장, 대기 Command·receipt·hold 저장 안 함, 불러오면 ExecutionGeneration +1, Newtonsoft는 Infrastructure만, 세대 폴더·HEAD·이전 3세대, HEAD 손상 시 commit 근거 복구(후퇴 없음, ADR-589에서 새로 정함), 형식 버전 거부(마이그레이션 없음), 전환 A·C 저장, F5·F8(Editor/Development, Console 로그), 자동 이어 하기 없음, 저장 경로 `persistentDataPath/Profiles/default/`(잠정). 7a(ADR-588)·7b(ADR-589)·7c·7d(ADR-590) 자동 테스트 완료(9389824)
- 7단계 이후 남은 것 (ADR-588~590):
  - 직접 확인(사용자): `M1_TestRoom`에서 F5 → 상자 옮기기 → F8로 되돌아오는지, Console 로그, F9 뒤 전환 저장 로그. 사용자 Editor에서의 컴파일과 Newtonsoft 패키지 해석(원래 프로젝트의 `packages-lock.json`은 사본에서 Unity가 만든 것을 복사함)
  - M4 2단계에서 플레이어 위치·시점·motor 속도 저장/복원을 처리했다(ADR-602). Main 9개 물건의 회전/속도는 M4 3단계에서 저장한다(ADR-603). 일반 M1/M3 소품의 회전은 미저장이며 등록된 화분의 회전/속도는 ADR-596 경로로 저장한다
  - F8은 실행 중인 세션의 저장만 불러온다. 게임을 다시 켠 뒤 이전 세션을 고르는 메뉴·자동 이어 하기는 없다. 오래된 세션 폴더 정리도 없다
  - NotRun: 전원 차단, 실제 디스크 부족, 백업 정리 중 종료(SAVE_T031), 씬 로딩 실패 재시도(SAVE_T040), Windows 파일 시스템·macOS→Windows 복원(SAVE_T056), 장기 저장 용량·성능(SAVE_T057·T058), 100회·메모리(원래 SAVE_T059), capture·load 시간 측정
  - 마이그레이션 틀, Delta, 압축, 클라우드, profile outbox, 자동 저장 주기, 비동기 worker, 저장 UI는 범위 밖
  - 손상된 현재 세대를 사용자에게 알리고 이전 세대를 고르게 하는 UI가 없다(지금은 Console 로그와 Corrupt 결과만)
  - 전환이 계속 실패할 때의 재시도 제한·안내(6단계에서 7단계로 넘긴 것)는 이번에도 다루지 않았다. 저장과 별개로 이후 단계에서 정한다
- 3b 구현에서 범위안과 다르게 정한 것 (ADR-580): 이벤트 상태는 Scheduled/Completed/Cancelled/Faulted만 쓴다(Executing·Deferred 상태 없음, 연기는 version·Deferrals로 표시). 예정 이벤트는 만드는 시각보다 뒤여야 한다. frame pass는 경계 밖에서 제출된 Command만 처리한다(프레임 분할과 무관한 결정성). 예외는 Tick 끝에 모아 던진다
- 줍기가 처리되기 전(1 프레임 안)에 씬을 다시 불러오면 처리된 줍기의 view가 다음 씬 로드 전까지 held로 표시되지 않을 수 있다. 세계 상태는 맞다 (ADR-579 Consequences)
- 시간 관련 임시값 (ADR-578): heartbeat 상한 `MaxHeartbeatsPerTick` 60(원문 수치 없음), Esc 커서 해제는 시간을 멈추지 않음, 메뉴·노트 정지 여부 미정(16-3 후보), 시계 표시 UI 없음
- M2 8단계 범위 (2026-12-06 사용자 승인 "권장안대로 진행"): 8a AB_007 예측 sandbox(엔진 없음, Command 없는 가정, 사망·회차 종료 관찰만, Stale 판정, horizon 10분·경계 예산 잠정, 지식 병합·UI·입력 키·비동기·RNG 없음), 8b AB_001 물체 하나의 정지·0.25 감속 PlayMode 실험(Domain `TimeModifier`·저장·입력 키 없음). 8a(ADR-591)·8b(ADR-592) 완료(6edebef). 8b는 권장안의 "테스트 방 Rigidbody" 대신 테스트가 만든 물체로 측정했다(ADR-592)
- 8단계 이후 남은 것 (ADR-591·592):
  - AB_007: 능력 발동(Command·사용 기록·비용·쿨다운), 관찰을 지식으로 가져오는 규칙(M3 claim·provenance), 예측 UI, 비동기 실행, 플레이어 행동 가정, 물리가 정하는 사건의 예측(지금은 NoPhysics), RNG 격리(LOOP_T052·DET_T006), 실제 콘텐츠 규모의 비용·정확도 측정
  - AB_001: 정지만 국소로 할지, 감속 방식(단일 scene에서 접촉 충격량이 맞지 않음), 정지 중 충격 축적, duration clock, Animator·AI·이벤트 시간, Domain `TimeModifier`와 저장(SAVE_T007), UNITY_T027. 회전·마찰·관절·고속·여러 물체·플레이어 접촉·테스트 방 상자 실험은 NotRun
- M2 완료 기준 점검 (Handover 4절 M2, 2026-12-06):
  - 한 능력: AB_009 자동 테스트 완료(ADR-583·584). 조작감 직접 확인 NotRun
  - 동일 회차 로드: 완료(ADR-588, SAVE_T002, LOOP_T008·T009)
  - reset/old generation 차단: 완료(ADR-585·588, LOOP_T040·T043, SAVE_T018)
  - 저장 장애 복구: fault injection 범위 완료(ADR-589). 전원 차단·실제 디스크 부족 NotRun
  - AB_001/007 기술 실험 착수: 완료(ADR-591·592)
  - QG_003(단일 능력/타임루프/초기화/계승)·QG_004(save/load·전환 장애 복구)의 자동 검증 범위는 위와 같다. M1과 같은 이유로 직접 플레이(염력 조작감, F9·F10, F5·F8) 확인 전까지 M2를 닫지 않는다
- M2 권장안 중 아직 확인받지 않은 것 (2026-12-04 제시): 프롤로그·Loop 000 제외(2026-12-09 M4 1단계 승인으로 확정), 템플릿 `InputSystem_Actions` 처리. 해당 단계 시작 전에 확인한다. AB_009 잠정 수치와 초기 효과는 2026-12-05 승인(5단계). Debug 사망 Command와 테스트용 사고 이벤트는 2026-12-05 승인(6단계). JSON serializer(Newtonsoft, Infrastructure만)는 2026-12-06 승인(7단계)
- 2026-11-26 전날 실행한 Unity Editor 프로세스가 "Hold on..." 상태로 멈춘 채 남아 있었다. 사용자가 새로 연 Editor와 같은 프로젝트를 동시에 열고 있었고, 사용자 승인으로 종료했다. Editor를 다시 켤 때는 이전 프로세스가 끝났는지 확인한다
- Play 시작 직후 Game 화면 밖에 있던 마우스의 움직임이 시점 회전으로 들어갈 수 있음 (ADR-572). 조작감 확인 때 처리 결정
- 템플릿 `Assets/InputSystem_Actions.inputactions`: 게임 입력은 `PastFutureControls`로 옮겼다. 템플릿 파일은 아직 project-wide actions로 등록되어 있다. 삭제하거나 등록을 해제할지 미정 (ADR-567, ADR-572)
- 앉기·게임패드·리바인딩 여부 미정 (ADR-572. 앉기는 GDD 13.13 후보 조작표에 Ctrl로 있다). 점프는 ADR-622에서 추가했다
- 2026-11-26 Editor.log에 `Unexpected transport error from import worker 1 (possible crash)` 1건. 이후 컴파일과 import는 정상. 원인 미확인, 조치하지 않음
- Windows 빌드 시 Unity가 tracked 설정 파일을 다시 저장할 수 있음 (ADR-571 Consequences). 특히 `UnityConnectSettings.asset`의 `m_Enabled` 0→1은 사본 첫 import에서 관찰됨. 원래 프로젝트에서 같은 일이 생기면 커밋 전 검토
- Windows Mono/IL2CPP 비교와 D3D11/D3D12 선택은 Windows 장비 확보 후 (Handover 16-17)
- `dotnet build PastFuture.Tests.EditMode.csproj`(2026-11-25)에서 CS0649 경고 1건: `AssemblyBoundaryTests.AsmdefData.noEngineReferences` (JsonUtility가 채우는 필드). Unity 컴파일에서는 경고 0건. 수정하지 않음
- Bootstrap이 아닌 씬에서 Editor Play할 때: Editor 전용으로 `GameBootstrapper`를 자동 생성 (ADR-574, 구현 2026-12-02). 테스트 실행은 씬 이름 `InitTestScene` 접두사로 감지하는 휴리스틱
- `Assets/Scenes/SampleScene.unity`는 Build 목록에서만 빠졌고 파일은 남아 있다. 삭제 여부 미정 (ADR-567)
- `productName`(`pastfuture`), `companyName`(`DefaultCompany`) 최종 이름 미정
- Mobile 품질 레벨 정리는 URP 품질 프로필 결정 때 (ADR-567)
- UnityYAMLMerge 연결 여부 (ADR-566)
- 저장 데이터 실제 경로 (16-16 미정). 2026-12-06부터 잠정으로 `persistentDataPath/Profiles/default/Sessions/<SessionId>/`(ADR-590). `.gitignore`의 `LocalSaves/`는 쓰지 않는 임시 이름
- GitHub 인증이 `credential.helper=store`(평문 저장) 방식이다. 키체인 전환 여부는 사용자 결정
- Unity Cloud에 프로젝트 ID가 등록되어 있음 (`cloudEnabled: 0`, 서비스 비활성)
- 전체 미결정 목록은 Handover 3절과 부록 A 17절
