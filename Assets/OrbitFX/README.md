# OrbitFX — 타격·사망·문·열쇠 파티클 키트

Orbit Breaker용으로 만든 파티클 묶음. 다른 Unity 프로젝트(URP·Built-in 모두)에 그대로 가져다 쓸 수 있다.

## 가져오기
1. `OrbitFX.unitypackage` 더블클릭 → Import.
2. 처음 가져오면 **자동으로** 텍스처·머티리얼·프리팹이 `OrbitFX/Resources/OrbitFX/`에 만들어진다.
   (안 되면 메뉴 **Tools > OrbitFX > Build All Effects**)
3. 미리보기: **Tools > OrbitFX > Create Preview Object** → Play. 모든 이펙트가 차례로 터진다.
4. 다시 내보내기: **Tools > OrbitFX > Export .unitypackage...**

프로젝트에 Unity **Particle Pack**이 있으면 불꽃·연기는 그 팩의 SmokePuff 플립북(6×6)과 Twinkle 별을 복사해 쓴다. 없으면 코드로 그린 대체 텍스처를 쓴다.

## 이펙트 목록 (`OrbitFX.` 상수 = 프리팹 이름)
| 상수 | 프리팹 | 내용 |
|---|---|---|
| DeathSpider | Death_Spider | 거미 사망: 섬광, 불꽃 플립북, 불똥, 잔불, 검은 연기, 충격파 링, 빛 |
| DeathKingSpider | Death_KingSpider | 왕거미 사망: 같은 불꽃 폭발 2배 크기·1.8배 양 |
| DeathRanged | Death_Ranged | 원거리 적 사망: 붉은 불꽃 폭발 |
| DeathShieldGolem | Death_ShieldGolem | 방패병(큐브골렘) 사망: 돌 큐브가 튀어 바닥에 튕김, 청색 코어 조각, 금속 불똥, 먼지 링 |
| DeathBossDataCubes | Death_Boss2_DataCubes | 2보스 사망: 초록 데이터 큐브·16진 숫자가 위로 떠오름, 글리치 사각형, 빛기둥, 링 |
| BossFootDust | Boss2_FootDust | 보스 발 미끄러짐 흙먼지 (+Z = 진행 방향, 먼지는 뒤로) |
| GunMuzzle | Gun_Muzzle | 총구 섬광 (+Z = 발사 방향) |
| GunHit | Gun_Hit | 총알 피격 불꽃 (+Z = 튀는 쪽). **색 지정** 가능 |
| EnemyProjectileHit | EnemyProjectile_Hit | 적 투사체 피격 (색 지정 가능) |
| DoorActivate | Door_Activate | 문 활성화 순간 (문 평면 = 로컬 XY, +Z = 앞) |
| DoorActiveLoop | Door_ActiveLoop | 열린 문 반복 (문에 자식으로) |
| DoorTeleport | Door_Teleport | 문으로 순간이동: 발밑에서 숫자 기둥이 솟음 |
| KeyAppear | Key_Appear | 열쇠 등장: 숫자가 모여들고 섬광 |
| KeyIdle | Key_Idle | 열쇠 대기 중: 은은한 오라, 반짝이, 도는 숫자 |
| KeyPickup | Key_Pickup | 열쇠 획득: 하늘로 기둥 + 아래에서 숫자가 옆으로 퍼지며 위로 말려 올라감 |

## 코드에서 쓰기
```csharp
using OrbitFXKit;

OrbitFX.Spawn(OrbitFX.DeathSpider, enemy.position);
OrbitFX.Spawn(OrbitFX.GunHit, hit.point, Quaternion.LookRotation(hit.normal), bulletColor); // 총알 색 불꽃
OrbitFX.Spawn(OrbitFX.GunMuzzle, muzzle.position, muzzle.rotation);

// 디졸브 (숫자 데이터 매트릭스): 칸마다 16진 숫자가 빛나며 사라짐
OrbitFXDissolve.On(player).DissolveOut(0.8f, () => LoadNextLevel());
OrbitFXDissolve.On(player).DissolveIn(0.6f);   // 끝나면 원래 머티리얼로 돌아옴

// 열쇠: 컴포넌트만 붙이면 숫자 모임 + 디졸브 등장, 주황 매트릭스 비 발광, 대기 오라
key.AddComponent<OrbitFXKey>().spinSpeed = 90f;
key.GetComponent<OrbitFXKey>().Pickup();       // 획득 이펙트 + 삭제
```

## 셰이더
- `OrbitFX/Particle`: 텍스처 × 정점색 × HDR 틴트, 블렌드는 머티리얼마다(가산/알파). URP·Built-in 공용.
- `OrbitFX/Dissolve`: 표면을 작은 칸으로 나눠 칸·열마다 무작위로 사라지고, 사라지기 직전 칸은 어두워지며 바뀌는 16진 숫자(`OrbitFX_Digits` 4×4 아틀라스)가 빛난다. `_FlowStrength`를 올리면 숫자 비(매트릭스 레인)가 표면을 흐른다(열쇠).
