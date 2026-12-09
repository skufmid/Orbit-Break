using UnityEngine;

// Gameplay numbers the designer edits in the Inspector: Assets/Resources/GameTuning.asset. Code reads GameTuning.I.X every time,
// so most edits apply at once in Play (values copied when something spawns - enemy HP/speed, boss HP - apply from its next spawn).
// Play-mode edits to an asset are NOT undone when Play stops. The defaults below are the original GameConstants values.
// Grid/level geometry stays in GameConstants (changing it would break the level assets).
[CreateAssetMenu(menuName = "Orbit Breaker/Game Tuning")]
public class GameTuning : ScriptableObject
{
    static GameTuning instance, fallback;
    public static GameTuning I
    {
        get
        {
            if (instance == null) instance = Resources.Load<GameTuning>("GameTuning");
            if (instance != null) return instance;
            if (fallback == null) // not cached as `instance`, so the asset is picked up once it exists
            {
                Debug.LogError("[OrbitBreaker] Assets/Resources/GameTuning.asset 이 없습니다. 기본값으로 실행합니다.");
                fallback = CreateInstance<GameTuning>();
            }
            return fallback;
        }
    }

    [Header("플레이어")]
    [Tooltip("최대 체력 (게임 시작 체력)")] public int MaxHp = 10;
    [Tooltip("피격 후 무적 시간 (초)")] public float InvulnTime = 1.2f;
    [Tooltip("스테이지 클리어 시 회복량")] public int StageClearHeal = 2;
    [Tooltip("마지막 스테이지 번호 (1-1 = 1, 1-5 = 5, 2-5 = 10). 이 스테이지를 깨면 다음 스테이지 대신 SUCCESS 화면")] public int FinalStage = 10;
    [Tooltip("이동 속도 (칸/초)")] public float PlayerSpeed = 11f;
    [Tooltip("점프 초속. 최고점 = v²/(2×중력) ≈ 2.61: 한 층(2칸)만 오른다. 많이 올리면 두 층을 넘는다")] public float JumpVel = 18.0f;
    [Tooltip("상승 중 중력 (음수). 플레이어·적·보스 공통")] public float Gravity = -62.0f;
    [Tooltip("하강 중 중력 (음수). 플레이어는 떨어지기 시작하면 Gravity에서 이 값까지 FallGravityRampTime 동안 늘어남, 적·보스·열쇠는 바로 이 값")] public float FallGravity = -124.0f;
    [Tooltip("플레이어가 떨어지기 시작한 뒤 중력이 Gravity에서 FallGravity까지 늘어나는 시간 (초)")] public float FallGravityRampTime = 1f;
    [Tooltip("점프 입력 버퍼 (초)")] public float JumpBufferTime = 0.14f;
    [Tooltip("발판을 떠난 뒤에도 점프되는 유예 (초)")] public float CoyoteTime = 0.11f;
    [Tooltip("발사 쿨다운 (초)")] public float ShootCooldown = 0.55f;
    [Tooltip("판정 키 (레이저 판정)")] public float PlayerHeight = 1.35f;
    [Tooltip("판정 반폭 (HTML 라디안, 레이저 판정)")] public float PlayerHalfAng = 0.085f;

    [Header("내 탄")]
    [Tooltip("속도 (칸/초). 거울로 꺾인 세로 탄도 같다")] public float ProjSpeed = 14f;
    [Tooltip("날아간 총거리(칸, 거울 반사 뒤 세로 거리 포함)가 이만큼이면 사라진다")] public float ProjRangeCells = 55f;
    [Tooltip("이 거리(칸)부터 흐려진다")] public float ProjFadeCells = 41.4f;
    [Tooltip("사거리의 마지막 이 칸 수 동안은 하트를 치지 않고 통과한다 (적·보스·나 피격은 그대로)")] public float ProjNoHeartLastCells = 10f;
    [Tooltip("판정 반지름 (적·보스·나 세로 판정에 더함)")] public float ProjRadius = 0.41f;
    [Tooltip("탄이 총구에서 나와 판정 줄(ShotHeight)로 옮겨 가는 시간 (초, 보이는 것만)")] public float MuzzleBlendTime = 0.1f;
    [Tooltip("이만큼 가야 나를 맞힐 수 있다 (HTML 라디안, 거울 반사마다 다시 셈)")] public float ProjArmAngle = 0.42f;
    [Tooltip("피해 (적·보스, 돌아와 나를 맞혀도 같음)")] public int PlayerShotDamage = 2;

    [Header("적 공통")]
    [Tooltip("적의 모든 공격 피해 (접촉, 탄, 미사일, 레이저, 폭탄)")] public int EnemyDamage = 2;
    [Tooltip("내 탄이 적을 맞히는 가로 폭 (HTML 라디안)")] public float EnemyHitArc = 0.10f;
    [Tooltip("내 탄 판정 중심 높이 (발 위)")] public float EnemyHitCenterY = 0.65f;
    [Tooltip("내 탄 판정 세로 반폭")] public float EnemyHitHalfY = 0.45f;
    [Tooltip("몸 접촉 가로 폭 (HTML 라디안)")] public float EnemyContactArc = 0.13f;
    [Tooltip("몸 접촉 세로 거리")] public float EnemyContactY = 0.95f;
    [Tooltip("적 탄·미사일·폭탄이 나를 맞히는 가로 폭 (HTML 라디안)")] public float EnemyShotHitArc = 0.12f;
    [Tooltip("적 탄이 나를 맞히는 세로 반폭")] public float EnemyShotHitHalfY = 0.65f;
    [Tooltip("탄 판정에서 내가 바라보는 쪽(총)만 이만큼 줄임 (월드 단위 ≈ 칸): 총에 맞아도 안 맞고 몸에만 맞음")] public float PlayerGunHitCut = 0.4f;
    [Tooltip("열쇠를 먹을 때 화면 흔들림 세기 (월드 단위)")] public float KeyShakeAmp = 0.12f;
    [Tooltip("열쇠를 먹을 때 화면 흔들림 시간 (초, 점점 약해짐)")] public float KeyShakeTime = 0.3f;
    [Tooltip("돌아온 내 탄이 나를 맞히는 가로 폭 (HTML 라디안)")] public float OwnShotHitArc = 0.14f;
    [Tooltip("돌아온 내 탄이 나를 맞히는 세로 반폭 (탄 반지름에 더함)")] public float OwnShotHitHalfY = 0.4f;
    [Tooltip("벽이 내 탄을 막는 여유 (칸). 클수록 벽 가장자리 근처에서 먼저 막힌다")] public float WallShotMargin = 0.3f;
    [Tooltip("벽이 적 탄을 막는 여유 (칸)")] public float WallEnemyShotMargin = 0.2f;

    [Header("걷는 적 (월드 1 / 2+)")]
    public int Walker1Hp = 2;
    public int Walker2Hp = 3;
    [Tooltip("칸/초")] public float Walker1Speed = 3f;
    [Tooltip("칸/초")] public float Walker2Speed = 3f;
    [Tooltip("추적형: 플레이어가 가로로 이만큼(칸) 이상 떨어져 있으면 다음 발판으로 점프")] public float ChaserGapJumpCells = 2f;
    [Tooltip("추적형: 착지 후 다시 점프하기까지 (초)")] public float ChaserJumpCooldown = 1f;
    [Tooltip("추적형(층 이동 walker): 플레이어가 가로(둘레, 짧은 쪽)로 이만큼(칸) 안에 있을 때만 층을 옮기거나 다음 발판으로 건넌다. 더 멀면 자기 층에서 가로로만 따라가고 발판 끝에서 멈춘다")] public float WalkerHopRangeCells = 7f;
    [Tooltip("거미 Walk 애니메이션 배속")] public float WalkerAnimSpeed = 1.5f;
    public int ScoreWalker = 100;

    [Header("사격형 (월드 1 / 2+)")]
    public int Shooter1Hp = 4;
    public int Shooter2Hp = 4;
    [Tooltip("칸/초")] public float Shooter1Speed = 2f;
    [Tooltip("칸/초")] public float Shooter2Speed = 3f;
    [Tooltip("탄 속도 (칸/초)")] public float Shooter1BoltSpeed = 5f;
    [Tooltip("탄 속도 (칸/초)")] public float Shooter2BoltSpeed = 5.5f;
    [Tooltip("사격 간격 (초) + 랜덤(아래). 플레이어 거리와 상관없이 이 간격마다 쏜다")] public float Shooter1FireInterval = 1.8f;
    [Tooltip("사격 간격 (초) + 랜덤(아래). 플레이어 거리와 상관없이 이 간격마다 쏜다")] public float Shooter2FireInterval = 2.8f;
    [Tooltip("사격 간격에 더하는 랜덤 최대 (초). 0 = 일정 간격")] public float ShooterFireRand = 0f;
    [Tooltip("첫 발 최소 (초)")] public float ShooterFirstShotMin = 1.5f;
    [Tooltip("첫 발에 더하는 랜덤 최대 (초)")] public float ShooterFirstShotRand = 2.0f;
    [Tooltip("탄 수명 (초)")] public float EnemyBoltLife = 3.4f;
    [Tooltip("쏘기 전 멈춰 서는 시간 (초). 사격형·뒤로 쏘는 적 (양방향은 BothTell). '이동 안 함'이면 예전처럼 바로 쏨")] public float ShooterFireTell = 0.3f;
    [Tooltip("쏜 뒤 멈춰 있는 시간 (초). 그다음 다시 걷는다")] public float ShooterFireHold = 0.3f;
    [Tooltip("앞·뒤로 쏘는 적 발사 클립(Attack2_PanelBarrage)에서 판을 던지는 순간 (클립 길이의 비율). 이 순간이 탄이 나갈 때에 맞게 클립 속도를 맞춘다")] [Range(0f, 1f)] public float ShooterClipRelease = 0.5f;
    [Tooltip("양쪽으로 쏘는 적 발사 클립(Attack3_Shriek)에서 웅크렸다 터지는 순간 (클립 길이의 비율)")] [Range(0f, 1f)] public float BothClipRelease = 0.45f;
    public int ScoreShooter = 150;

    [Header("뒤로 쏘는 원거리 적 (체력·이동·사격 간격은 사격형과 같음)")]
    [Tooltip("탄 속도 (칸/초). 플레이어 반대쪽으로 쏴서 원통을 돌아 뒤에서 맞힌다")] public float BackBoltSpeed = 7f;
    [Tooltip("탄이 날아가는 거리 (칸). 둘레 36칸보다 길어야 한 바퀴 돌아온다")] public float BackBoltRangeCells = 40f;

    [Header("양방향 원거리 적 (체력·이동·사격 간격은 사격형과 같음)")]
    [Tooltip("쏘기 전 예고 (초): 멈춰 서고 연두 불꽃이 튐")] public float BothTell = 0.4f;
    [Tooltip("탄 속도 (칸/초). 양쪽으로 한 발씩 동시에")] public float BothBoltSpeed = 7f;
    [Tooltip("탄이 날아가는 거리 = 스테이지 둘레 + 이 칸 수 (반대쪽 탄이 원통을 돌아 플레이어 뒤에서 오도록)")] public float BothBoltRangeExtra = 4f;
    public int ScoreShooterBoth = 200;

    [Header("레이저 드론")]
    public int LaserDroneHp = 4;
    [Tooltip("칸/초")] public float LaserDroneSpeed = 5f;
    [Tooltip("레이저 길이 (칸, 가로·세로). 같은 층에서는 (사거리-2)칸까지 다가간다")] public float LaserRange = 5f;
    [Tooltip("빨간 경고선 (초)")] public float LaserWarnTime = 0.6f;
    [Tooltip("레이저가 피해를 주는 시간 (초)")] public float LaserActiveTime = 0.25f;
    [Tooltip("공격 뒤 쿨다운 (초)")] public float LaserCooldown = 1.65f;
    [Tooltip("레이저 굵기 (보이는 굵기와 판정)")] public float LaserThickness = 0.3f;
    [Tooltip("세로 레이저: 같은 열로 보는 가로 오차 (칸)")] public float LaserAlignCells = 0.25f;
    [Tooltip("떠 있는 높이 = 몸통 중심·레이저 높이 (층 위)")] public float LaserEmitY = 0.7f;
    public int ScoreLaserDrone = 200;

    [Header("방패병")]
    public int ShieldHp = 4;
    [Tooltip("방패병 보이는 크기 배수 (판정은 그대로)")] public float ShieldSoldierScale = 1.3f;
    [Tooltip("방패 보이는 크기 배수 (방패병 배수에 더해, 판정은 방향만)")] public float ShieldScale = 2f;
    [Tooltip("Smart: 내 탄이 이 시간(초) 안에 닿을 쪽으로 방패를 돌린다")] public float ShieldSmartTurnLead = 2f;
    [Tooltip("반사 방패병이 내 탄을 되받아칠 때 방패가 노랗게 번쩍이는 시간 (초). 방향을 바꿀 때는 번쩍이지 않음")] public float ShieldTurnFlash = 0.25f;
    public int ScoreShield = 200;

    [Header("지면 파괴병")]
    public int BreakerHp = 6;
    [Tooltip("순찰 (칸/초)")] public float BreakerSpeed = 2.5f;
    [Tooltip("내려치러 끝으로 갈 때 (칸/초)")] public float BreakerRushSpeed = 4f;
    [Tooltip("망치 들기 = 예고 (초)")] public float BreakerTellTime = 0.8f;
    [Tooltip("내려치기 (초)")] public float BreakerSwingTime = 0.15f;
    [Tooltip("파괴 후 다음 파괴까지 (초)")] public float BreakerCooldown = 3f;
    [Tooltip("플레이어가 망치병과 같은 플랫폼에 서 있으면: 망치병이 제자리에서 내려쳐 자기가 서 있는 곳(망치병 가운데로 이 폭, 칸)만 남기고 그 플랫폼을 부순다. 1.75 = 몸 접촉 폭")] public float BreakerOwnKeepCells = 1.75f;
    [Tooltip("그렇게 부서진 자기 플랫폼이 다시 생기기까지 (초)")] public float BreakerOwnRespawnTime = 1f;
    [Tooltip("보스 스테이지(X-5)에서 가운데 원기둥(보이는 것만)의 반지름 배수. 판정·플랫폼·카메라는 그대로")] public float BossTowerScale = 0.5f;
    [Tooltip("가운데 원기둥 회로선을 타고 올라가는 불빛의 속도 (1 = 킷과 같음). 스테이지를 다시 만들 때 적용")] public float TowerFlowSpeed = 1f;
    [Tooltip("그 불빛의 밝기 (0 = 끔). 스테이지를 다시 만들 때 적용")] public float TowerFlowIntensity = 0.06f;
    [Tooltip("발판·바닥·천장 바깥 면 회로선 불빛의 밝기 (0 = 끔, 속도는 TowerFlowSpeed). 스테이지를 다시 만들 때 적용")] public float PlatformFlowIntensity = 0.05f;
    [Tooltip("천장 두께 (윗면은 층 선, 여기서 아래로). 점프하면 아랫면에 머리가 닿음")] public float CeilingThickness = 0.45f;
    [Tooltip("부서진 플랫폼이 다시 생기기까지 (초)")] public float PlatformRespawnTime = 3f;
    [Tooltip("노란 플랫폼: 플레이어가 한 번이라도 밟으면 이만큼(초) 뒤 부서짐 (그동안 깜박임, 내려가거나 다시 밟아도 그대로 셈)")] public float YellowStandTime = 1f;
    [Tooltip("움직이는 플랫폼 테두리 색 (16진수 RGB, 보통 플랫폼은 하늘색)")] public int MovingPlatformRim = 0x2dd4bf;
    public int ScoreBreaker = 200;

    [Header("근접 거미")]
    public int SpiderHp = 4;
    [Tooltip("순찰 (칸/초)")] public float SpiderSpeed = 3f;
    [Tooltip("정면에서 오는 내 탄이 이 시간(초) 안에 닿으면 바로 위 플랫폼 밑으로 피한다 (뒤에서 오는 탄은 모른다)")] public float SpiderSenseTime = 0.5f;
    [Tooltip("천장으로 오르는 시간 = 내려오는 시간 (초, 층 차이 1층마다; 거미·왕거미 공통). 예전 오르기 0.15·내리기 0.5")] public float SpiderClimbTime = 0.1154f;
    [Tooltip("매달려 있는 시간 (초). 그동안 온 탄은 아래로 지나가고, 시간이 끝나면 무조건 내려온다")] public float SpiderHangTime = 0.7f;
    [Tooltip("매달렸다가 바닥에 돌아온 뒤 다시 매달리지 못하는 시간 (초, 거미만, 왕거미는 해당 없음)")] public float SpiderClingCooldown = 1.5f;
    [Tooltip("매달렸을 때 몸 판정이 올라가는 높이 (1.1 넘으면 같은 층 탄을 피함)")] public float SpiderHangHeight = 1.5f;
    [Tooltip("크기 배수 (보이는 크기와 맞는 판정 함께, 프리팹 Spider 루트 크기와 같게)")] public float SpiderScale = 0.7f;
    [Tooltip("거꾸로 붙을 수 있는 위 플랫폼: 최소 층 차이 (가장 가까운 것)")] public int SpiderClingMinTiers = 1;
    [Tooltip("거꾸로 붙을 수 있는 위 플랫폼: 최대 층 차이. 오르기·내려오기 시간은 층 차이만큼 곱해진다")] public int SpiderClingMaxTiers = 2;
    public int ScoreSpider = 150;

    [Header("반사 방패병 (레벨 타입 ShieldAbsorb)")]
    public int AbsorbHp = 6;
    [Tooltip("반사할 때 방패를 뻗었다 돌아오는 시간 (초)")] public float ReflectPoseTime = 0.25f;
    [Tooltip("반사할 때 방패가 앞으로 뻗는 거리")] public float ReflectPush = 0.35f;
    [Tooltip("기본·똑똑한·돌진 방패병이 탄을 막을 때 방패를 뻗었다 돌아오는 시간 (초)")] public float BlockPoseTime = 0.25f;
    [Tooltip("기본·똑똑한·돌진 방패병이 탄을 막을 때 방패가 앞으로 뻗는 거리")] public float BlockPush = 0.35f;
    [Tooltip("막기·반사 자세: 상체(spine 본)를 앞으로 숙이는 각도 (도)")] public float ShieldThrustLean = 18f;
    [Tooltip("막기·반사 자세: 방패를 몸 가운데로 옮기는 정도 (0 = 그대로 옆, 1 = 정확히 가운데)")] [Range(0f, 1f)] public float ShieldThrustCenter = 0.9f;
    public int ScoreAbsorb = 250;

    [Header("돌진 방패병")]
    public int ChargeHp = 6;
    [Tooltip("같은 층에서 플레이어가 이 거리(칸) 안이면 돌진한다")] public float ChargeRange = 4f;
    [Tooltip("돌진 전 예고 (초, 방패가 노랗게)")] public float ChargeTellTime = 0.4f;
    [Tooltip("돌진 속도 (칸/초)")] public float ChargeSpeed = 10f;
    [Tooltip("돌진 최대 거리 (칸). 자기 플랫폼 끝·벽에서도 멈춤")] public float ChargeDistance = 6f;
    [Tooltip("밀어내는 거리 (칸)")] public float ChargePushCells = 4f;
    [Tooltip("밀어내는 시간 (초)")] public float ChargePushTime = 0.25f;
    [Tooltip("돌진 뒤 다시 돌진하기까지 (초)")] public float ChargeCooldown = 1.5f;
    public int ScoreCharge = 250;

    [Header("미는 방패병 (레벨 타입 ShieldPush, 파란 방패병)")]
    public int PushHp = 5;
    [Tooltip("걷는 속도 (칸/초). 같은 층에 플레이어가 있으면 그쪽으로, 없으면 자기 플랫폼을 오가며 순찰")] public float PushWalkSpeed = 1.5f;
    [Tooltip("걷기 클립(ShieldBot Walk) 재생 배속. 발이 미끄러져 보이면 조절")] public float PushWalkAnimSpeed = 1f;
    [Tooltip("닿은 플레이어를 밀어내는 거리 (칸). 피해는 없음")] public float PushCells = 6f;
    [Tooltip("밀어내는 시간 (초). 짧을수록 빠르게 밀림")] public float PushTime = 0.6f;
    public int ScorePush = 200;

    [Header("왕거미 (1-5 보스). 천장 피하기 시간·높이는 근접 거미 값")]
    public int KingHp = 24;
    [Tooltip("플레이어를 따라 걷는 속도 (칸/초)")] public float KingSpeed = 3f;
    [Tooltip("몸·판정 크기 배수 (내 탄 판정, 접촉, 돌진 접촉, 매달릴 때 높이). 보이는 크기는 프리팹 루트(1.365)와 같게")] public float KingHitScale = 1.365f;
    [Tooltip("첫 공격까지 (초)")] public float KingFirstAttackDelay = 2f;
    [Tooltip("공격이 끝나고 다음 공격까지 (초). 한 바퀴 돌진 → 큰 투사체 번갈아. 이 사이에만 천장으로 피한다")] public float KingAttackInterval = 2.5f;
    [Tooltip("한 바퀴 돌진 전 웅크리는 예고 (초)")] public float KingLapTell = 0.6f;
    [Tooltip("한 바퀴 돌진 속도 (칸/초). 36칸 둘레면 2초에 한 바퀴")] public float KingLapSpeed = 18f;
    [Tooltip("왕거미 몸 높이(지금 있는 층)에 내 탄이 이 개수 이상이면 예고 없이 바로 한 바퀴 돌진하고 그 탄들을 부순다. 돌진 중엔 무적(맞는 탄은 부서짐)")] public int KingShotsChargeCount = 5;
    [Tooltip("공격(한 바퀴 돌진·큰 투사체)을 시작할 때 플레이어가 이 층 이상이면 천장에서, 아니면 바닥에서 한다")] public int KingHangLapMinTier = 2;
    [Tooltip("왕거미가 거꾸로 매달리는 천장 층 (그 층의 플랫폼·천장 밑면 높이로 링을 돈다, 끊긴 곳도 같은 높이로). 그 층에 아무것도 없으면 늘 바닥")] public int KingCeilTier = 4;
    [Tooltip("천장에서 쏘는 큰 투사체가 날아가는 층 (그 층에 선 플레이어 높이)")] public int KingCeilShotTier = 3;
    [Tooltip("바닥에서 안 부서지는 1층 플랫폼에 올라타거나 내려오는 시간 (초, 2 높이)")] public float KingObstacleHopTime = 0.2f;
    [Tooltip("천장 돌진 중 4층 빈 칸을 건너뛸 때 매달린 높이에서 가장 많이 처지는 깊이 (4칸 미만 빈 칸은 비례해서 덜)")] public float KingGapSag = 1f;
    [Tooltip("천장 돌진 중 양쪽 이 칸 안에 4층이 있어야 빈 칸을 점프로 건넌다. 더 넓거나 4층이 없으면 예전처럼 같은 높이로 지나감")] public float KingGapMaxCells = 10f;
    [Tooltip("평소 따라갈 때 플레이어가 반대 높이(바닥↔천장)의 접촉 범위에 있고 둘레 위치 차이가 이 폭 안(HTML 라디안 × 왕거미 크기, 몸 접촉 폭 0.13과 같음)이면 그 높이로 옮겨 붙는다")] public float KingLevelSwitchArc = 0.13f;
    [Tooltip("높이를 바꾼(또는 회피로 올라간) 뒤 다시 바꿀 수 있기까지 (초)")] public float KingLevelSwitchCooldown = 1f;
    [Tooltip("한 바퀴 돌진에 부딪혔을 때 피해")] public int KingLapDamage = 2;
    [Tooltip("왕거미·지상 보스(2보스)의 몸·돌진에 맞았을 때 보스 반대쪽으로 밀리는 거리 (칸). 서 있던 플랫폼은 뚫고 한 층 떨어진다 (바닥이면 밀리기만)")] public float BossKnockCells = 1.5f;
    [Tooltip("그 밀림에 걸리는 시간 (초)")] public float BossKnockTime = 0.2f;
    [Tooltip("큰 투사체 개수")] public int KingBigShotCount = 3;
    [Tooltip("큰 투사체 사이 간격 (초)")] public float KingBigShotGap = 0.8f;
    [Tooltip("첫 큰 투사체 전 예고 (초)")] public float KingBigShotTell = 0.5f;
    [Tooltip("큰 투사체 속도 (칸/초)")] public float KingBigShotSpeed = 6f;
    [Tooltip("큰 투사체 크기 배수 (보이는 크기와 맞는 판정 함께)")] public float KingBigShotScale = 2.2f;
    [Tooltip("큰 투사체가 날아가는 층 (그 층에 선 플레이어 높이). 0 = 바닥")] public int KingBigShotTier = 0;
    [Tooltip("큰 투사체 사거리 (칸)")] public float KingBigShotRangeCells = 36f;
    [Tooltip("큰 투사체 피해")] public int KingBigShotDamage = 2;
    [Tooltip("한 바퀴 돌진 경고: 바닥 빨간 링이 다 켜질 때까지 (초). 돌진을 시작하면(뛰어내리기 포함) 켜지고 한 바퀴가 끝나면 꺼진다")] public float KingLapWarnFadeIn = 0.3f;
    [Tooltip("한 바퀴 돌진 경고 링의 최대 불투명도 (0~1)")] public float KingLapWarnAlpha = 0.6f;
    [Tooltip("한 바퀴 돌진 경고 링이 깜빡이는 속도 (회/초)")] public float KingLapWarnPulse = 3f;
    [Tooltip("한 바퀴 돌진 경고 링 높이 (바닥 윗면 위, z-fighting 방지)")] public float KingLapWarnHeight = 0.03f;
    [Tooltip("한 바퀴 돌진 중 Walk 애니메이션 배속 (거미 Walk 배속에 곱함)")] public float KingLapAnimSpeed = 2.5f;

    [Header("보스 (지상)")]
    [Tooltip("체력 = 기본 + 월드당 × (월드-1)")] public int BossBaseHp = 30;
    public int BossHpPerWorld = 10;
    [Tooltip("칸/초")] public float BossSpeed = 6f;
    [Tooltip("첫 공격까지 (초, 공중 보스도)")] public float BossFirstAttackDelay = 3.0f;
    [Tooltip("공격 사이 걷는 시간 (초) + 랜덤 (공중 보스도). 공격은 돌진 → 미사일 → 돌진 … 번갈아")] public float BossAttackInterval = 3.0f;
    public float BossAttackRand = 1.0f;
    [Tooltip("돌진 예고: 멈춰서 발 구르기 (초)")] public float BossChargeTell = 0.7f;
    [Tooltip("돌진 속도 (칸/초)")] public float BossChargeSpeed = 16f;
    [Tooltip("돌진이 예고 끝 때 플레이어 자리를 지나 더 가는 거리 (칸). 벽에 닿으면 바로 멈춤")] public float BossChargeOvershoot = 3f;
    [Tooltip("돌진 거리 배율: (플레이어 자리까지 + 지나가는 거리) × 이 값, 최대 BossChargeMaxCells. 1 = 처음 거리 (2에서 3으로 1.5배)")] public float BossChargeDistanceScale = 3f;
    [Tooltip("돌진 최대 거리 (칸, 미끄러짐 제외). 예전 반 바퀴(18칸)에서 1.5배")] public float BossChargeMaxCells = 27f;
    [Tooltip("돌진 거리 (바퀴 수, 미끄러짐 제외). 1.5 = 한 바퀴 반, 벽에 닿으면 멈춤. 0이면 위의 배율·최대 거리 규칙(플레이어 자리까지 + 지나가는 거리)")] public float BossChargeLaps = 1.5f;
    [Tooltip("플레이어가 이 층 이상(발 높이 기준)에 있으면 돌진 차례라도 미사일을 쏜다 (돌진은 다음 차례로 미룸)")] public int BossMissileOnlyTier = 3;
    [Tooltip("걷는 중·돌진 뒤 미끄러지거나 서 있는 중에 이 횟수를 넘게 맞으면(기본 5번째 타) 그걸 끊고 바로 다음 공격을 시작")] public int BossHitsToSkip = 4;
    [Tooltip("보스가 플레이어 쪽으로 몸을 돌리는 최소 간격 (초). 바로 위층에 서 있을 때 좌우로 계속 뒤집히는 것 방지")] public float BossTurnInterval = 1f;
    [Tooltip("돌진 끝에 관성으로 더 미끄러지는 거리 (칸). 0 = 바로 멈춤. 벽에 닿으면 바로 멈춤")] public float BossChargeSlide = 7f;
    [Tooltip("미끄러지는 시간 (초). 돌진 속도로 시작해 앞쪽에서 대부분 줄고 끝으로 갈수록 기어가듯 느려져 0이 됨")] public float BossChargeSlideTime = 2f;
    [Tooltip("돌진이 멈춘 뒤 제자리에 가만히 서 있는 시간 (초). 이동·방향 전환·공격 없음")] public float BossChargeRecover = 1f;
    [Tooltip("맵에 내 탄이 이 개수 이상이면 보스가 예고 없이 바로 돌진하고, 그 돌진이 내 탄을 모두 부순다 (돌진·미끄러지는 동안은 원래 무적)")] public int BossShotsChargeCount = 6;
    [Tooltip("미사일 공격: 첫 발까지 (초)")] public float BossMissileTell = 0.4f;
    [Tooltip("미사일 수 (플레이어 쪽으로)")] public int BossMissileCount = 3;
    [Tooltip("미사일 사이 간격 (초)")] public float BossMissileGap = 0.35f;
    [Tooltip("마지막 미사일 뒤 다시 걷기까지 (초)")] public float BossMissileRecover = 0.5f;
    [Tooltip("미사일 높이 (보스 발 위). 머리 뼈(head)를 못 찾을 때만 씀, 보통은 얼굴에서 나감")] public float BossMissileY = 1.15f;
    [Tooltip("(지금 안 씀: 미사일은 쏠 때 플레이어를 향해 직선으로 날아감) 미사일 약한 유도: 플레이어 높이로 위아래 따라가는 속도 (유닛/초, 0 = 직진)")] public float BossMissileHoming = 1.2f;
    [Tooltip("(지금 안 씀) 발사 직후 강한 유도 시간 (초): 이 동안 플레이어 높이를 빠르게 따라가고, 그 뒤엔 위의 약한 유도")] public float BossMissileStrongTime = 1.5f;
    [Tooltip("(지금 안 씀) 강한 유도 세기 (1/초): 매초 높이 차이를 1 − e^(−값)만큼 줄임. 3이면 0.5초에 78%, 1.5초에 99%")] public float BossMissileStrongRate = 3f;
    [Tooltip("보스 미사일이 나를 맞히는 판정 크기 배율 (적 탄 판정 EnemyShotHitArc·EnemyShotHitHalfY에 곱함). 1이면 일반 적 탄과 같음; 작을수록 3연발 사이·위로 피하기 쉬움")] public float BossMissileHitScale = 0.6f;
    [Tooltip("칸/초")] public float BossMissileSpeed = 8f;
    [Tooltip("날아가는 시간 (초). 거리 = 속도 × 이 시간 (예전 4.2초에서 20% 늘림)")] public float BossMissileLife = 5.04f;
    [Tooltip("플레이어가 보스에서 이 거리(칸)보다 멀면 가운데 미사일 한 발은 반대쪽으로 쏴서 원통을 돌아 뒤에서 온다")] public float BossMissileBackRange = 10f;
    [Tooltip("공중 보스 공격 길이 (초)")] public float BossAttackEnd = 1.85f;
    [Tooltip("내 탄 판정 가로 폭 (HTML 라디안)")] public float BossHitArc = 0.28f;
    public float BossHitBottom = 0.4f;
    public float BossHitTop = 5.2f;
    [Tooltip("몸 접촉 가로 폭 (HTML 라디안)")] public float BossContactArc = 0.22f;
    public float BossContactBottom = 0.5f;
    public float BossContactTop = 4.9f;
    public int ScoreBoss = 1000;

    [Header("보스 (공중)")]
    [Tooltip("칸/초")] public float FlyBossSpeed = 2f;
    [Tooltip("위아래 흔들림 크기")] public float FlyBossBob = 0.2f;
    [Tooltip("폭탄 낙하 (칸/초)")] public float BombSpeed = 6f;
    [Tooltip("-2·0·+2칸 폭탄 (초)")] public float BombVolley1Time = 0.45f;
    [Tooltip("-1·+1칸 폭탄 (초)")] public float BombVolley2Time = 1.25f;
    [Tooltip("폭탄 간격 (칸)")] public float BombSpreadCells = 2f;
    [Tooltip("보스 스테이지(지상 보스·왕거미) 카메라 화면 중심 (발 위)")] public float BossCamCenter = 3.2f;
    [Tooltip("보스 스테이지 화면 위아래 반폭")] public float BossCamHalfHeight = 6f;
    [Tooltip("지상 보스(2-5 등) 카메라 높이 / 깊이: 클수록 더 위에서 내려다봄 (보통 CamPitch 0.16)")] public float BossCamPitch = 0.6f;
    [Tooltip("공중 보스 중 카메라 화면 중심 (발 위)")] public float FlyBossCamCenter = 5f;
    [Tooltip("공중 보스 중 화면 위아래 반폭")] public float FlyBossCamHalfHeight = 6.5f;

    [Header("열쇠")]
    [Tooltip("먹는 가로 거리 (칸)")] public float KeyPickupCells = 0.7f;
    [Tooltip("먹는 세로 거리")] public float KeyPickupY = 1.0f;

    [Header("하트")]
    [Tooltip("크기 배수 (판정 반지름 = 0.4 × 배수). 보이는 크기는 프리팹")] public float HeartScale = 1.3f;
    [Tooltip("하트를 맞히는 내 탄 심 반지름 (칸)")] public float HeartShotRadius = 0.35f;
    [Tooltip("부서질 때 잃는 체력")] public int HeartBreakDamage = 1;
    [Tooltip("부서진 뒤 재시작까지 배너 (초)")] public float HeartRestartDelay = 1.5f;

    [Header("가시")]
    [Tooltip("닿으면 잃는 체력")] public int SpikeDamage = 2;
    [Tooltip("판정 가로 반폭 (칸, 가시 칸 중심에서 플레이어 중심까지). 보이는 크기는 프리팹")] public float SpikeHalfCells = 0.6f;
    [Tooltip("판정 높이 (가시가 박힌 면에서 발까지)")] public float SpikeHeight = 0.4f;

    [Header("거울")]
    [Tooltip("밀리는 속도 (칸/초)")] public float MirrorPushSpeed = 7f;
    [Tooltip("플레이어와 거울 중심이 닿는 거리 (칸)")] public float MirrorContact = 0.8f;
    [Tooltip("놓은 거울이 칸 중심으로 미끄러지는 속도 (칸/초)")] public float MirrorSnapSpeed = 4f;

    [Header("출구")]
    [Tooltip("들어가는 가로 폭 (HTML 라디안)")] public float ExitEnterArc = 0.22f;
    [Tooltip("들어가는 세로 거리")] public float ExitEnterY = 1.15f;
    [Tooltip("열린 문에서 이 가로 폭(HTML 라디안) 안에 땅을 딛고 들어오면 조작이 잠기고 문 정중앙까지 스스로 걸어간다")] public float ExitAutoArc = 0.35f;
    [Tooltip("열린 문에서 이 가로 거리(칸) 안에 처음 오면 door open + key appear 소리가 같이 한 번 난다 (맵당 한 번, 하트 재시작 뒤엔 다시). 스스로 걸어 들어가는 폭(ExitAutoArc, 약 2.4칸)보다 커야 그 전에 들린다")] public float DoorNearCells = 5f;
    [Tooltip("위 소리의 세로 거리 (문 바닥에서 발까지). 한 층(2)보다 작으면 위·아래층에서는 안 난다")] public float DoorNearY = 1.5f;
    [Tooltip("문 정중앙에서 엘리베이터 안(원기둥 쪽)으로 걸어 들어가는 거리 (순간이동 0.9초 동안). 0.5쯤부터 포드 안 초록 유리 뒤로 들어가 흐려 보임")] public float ExitWalkInDepth = 0.3f;
    [Tooltip("잠긴 문에 닿았을 때 '모든 적을 처치하고 열쇠를 얻어야 합니다.' 배너 시간 (초)")] public float LockedDoorMsgTime = 2f;
    [Tooltip("출구 엘리베이터(보이는 것만)를 걷는 원에서 원기둥 쪽으로 넣는 거리. 1.1이면 36칸에서 뒤쪽이 원기둥에 묻히고 앞면이 캐릭터 뒤 0.37. 판정 위치는 그대로")] public float DoorInset = 1.1f;
    [Tooltip("열쇠를 먹으면 엘리베이터가 앞(카메라 쪽)으로 서서히 나오는 거리. 열린 앞면 안에 플레이어가 서게 되어 계속 보인다. 0.9쯤부터 바닥 턱이 발을 가림")] public float DoorRise = 0.6f;
    [Tooltip("엘리베이터가 나오며 빨강에서 초록으로 바뀌는 시간 (초)")] public float DoorRiseTime = 1f;

    [Header("소리")]
    [Tooltip("배경음악(OB - Main theme) 볼륨 0~1")] [Range(0f, 1f)] public float BgmVolume = 0.48f; // balanced: ~6 dB under the gunshot at the default sliders
    [Tooltip("일시정지·게임오버 때 배경음악에 곱하는 값")] [Range(0f, 1f)] public float BgmDuck = 0.35f;
    [Tooltip("총소리(OB - GUN1~5) 볼륨 0~1")] [Range(0f, 1f)] public float GunVolume = 0.88f; // balanced: ~-21 dBFS (loudest 400 ms) at the default SFX slider
    [Tooltip("작은 유령(슈터) 탄 소리 볼륨 (dB, 0 = 다른 적 소리와 같은 크기). 쏠 때 소리와 날아가는 루프에 같이 적용")] [Range(-20f, 0f)] public float ShooterBoltDb = -8f;
    [Tooltip("발소리 간격 (초). 땅 위에서 달리는 동안")] public float FootstepInterval = 0.3f;
    [Tooltip("이 속도보다 빠르게 떨어져 착지하면 높은 착지음 (OB - player high landing). 측정값: 제자리 점프 착지 ≈ 19, 4칸(두 층) 낙하 ≈ 24")] public float HighLandingSpeed = 22f;

    [Header("카메라")]
    [Tooltip("화면에 보이는 칸 수 (카메라 거리·안개)")] public float CamVisibleCells = 16f;
    [Tooltip("플레이어 깊이에서 화면 위아래 반폭")] public float CamHalfHeight = 5.2f;
    [Tooltip("카메라 높이 / 깊이")] public float CamPitch = 0.16f;
    [Tooltip("화면 중심 (발 위)")] public float CamFrameCenter = 1.5f;
    [Tooltip("스테이지 시작 연출: 출구(엘리베이터)에서 플레이어 시작 위치로 시야가 옮겨 가는 시간 (초)")] public float IntroPanTime = 1.0f;
    [Tooltip("스테이지 시작 연출: 처음에 출구를 비추고 있는 시간 (초)")] public float IntroHoldTime = 0.8f;
    [Tooltip("스테이지 시작 연출: 시작 위치에 도착한 뒤 플레이어가 나타나는(디졸브 거꾸로) 시간 (초). 끝나면 조작 시작")] public float IntroAppearTime = 0.6f;
    [Tooltip("스테이지 시작 소리(OB - stage start) 뒷부분 '싀위우웅'을 플레이어가 초록빛으로 나타나기 몇 초 전에 틀지 (뒷부분 첫 0.1초는 소리가 아주 작아서, 0.1이면 '싀'가 나타나는 순간에 맞음)")] public float StageStartLead = 0.1f;
    [Tooltip("플레이어 위치 안개 농도")] public float FogAtPlayer = 0.248f;

    [Header("점수")]
    public int ScoreStageClear = 300;

    // Derived values
    public float ProjMaxAngle => CylMath.Rad(ProjRangeCells);   // cells -> ring angle of the current stage
    public float ProjFadeStart => CylMath.Rad(ProjFadeCells);
    public float ProjNoHeartStart => CylMath.Rad(ProjRangeCells - ProjNoHeartLastCells);
    public float HeartRadius => 0.4f * HeartScale;       // cells, crystal body around its centre
}
