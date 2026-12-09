using System;
using System.Collections.Generic;
using UnityEngine;

public enum Lang { En, Ko }

// Minimal localization. The English source string is the key (English is the default language): T(en) returns the
// Korean text when the language is Korean and the table has it, otherwise the string itself.
// New UI text = write it in English, add one row below.
public static class Loc
{
    const string PrefKey = "orbit_breaker_lang";
    static Lang? cur;

    public static Lang Current => cur ??= (Lang)Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, (int)Lang.En), 0, 1);
    public static event Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { cur = null; Changed = null; } // domain reload may be off

    public static void Set(Lang l)
    {
        bool changed = Current != l;
        cur = l;
        PlayerPrefs.SetInt(PrefKey, (int)l);
        PlayerPrefs.Save();
        if (changed) Changed?.Invoke();
    }

    // 일반 tab's "reset": language back to English. Later General rows reset themselves here too.
    public static void ResetGeneral() => Set(Lang.En);

    public static bool Has(string en) => Ko.ContainsKey(en);
    // A "|context" suffix tells apart two uses of one English word ("EXIT" door vs "EXIT|menu"); it is never shown.
    public static string T(string en) => Current == Lang.Ko && Ko.TryGetValue(en, out var s) ? s : en.Contains("|") ? en.Substring(0, en.IndexOf('|')) : en;

    static readonly Dictionary<string, string> Ko = new Dictionary<string, string>
    {
        // HUD
        ["HP"] = "체력", ["SCORE"] = "점수", ["STAGE"] = "스테이지", ["ENEMIES"] = "남은 적", ["EXIT"] = "출구", ["KEY"] = "열쇠",
        ["BOSS"] = "보스전", ["OPEN"] = "열림", ["LOCKED"] = "닫힘",
        ["II Pause"] = "II 일시정지", ["♪ Sound"] = "♪ 소리", ["♪ Muted"] = "♪ 음소거",
        // banners (StageController.BannerText)
        ["The heart broke — restarting the stage"] = "하트가 부서졌습니다 — 스테이지 재시작",
        ["Defeat all enemies"] = "적을 모두 처치하세요",
        ["Key acquired! Door open"] = "열쇠 획득! 문 개방",
        ["Grab the key!"] = "열쇠를 획득하세요",
        // start / pause / game over
        ["TEMP TEST · STAGE SELECT"] = "임시 테스트용 · 스테이지 선택",
        ["START GAME"] = "게임 시작", ["Settings"] = "설정",
        ["Paused"] = "일시정지", ["Catch your breath. Every shot on the cylinder is frozen."] = "잠시 숨을 고르세요. 원기둥 위의 탄환들은 멈춰 있습니다.",
        ["RESUME"] = "계속하기", ["Restart from the beginning"] = "처음부터 다시하기",
        ["MISSION FAILED"] = "작전 실패", ["You ran out of health on the cylinder."] = "원기둥 위에서 체력을 모두 소진했습니다.",
        ["FINAL SCORE"] = "최종 점수", ["BEST / STAGE"] = "최고 기록 / 웨이브", ["TRY AGAIN"] = "다시 도전",
        // game-over reasons (Damage(...) texts)
        ["Hit by your own shot that came around the cylinder!"] = "원기둥을 돌아온 내 투사체에 피격되었습니다!",
        ["You ran out of health colliding with the boss."] = "보스와 충돌해 체력을 모두 소진했습니다.",
        ["You ran out of health colliding with an enemy."] = "적과 충돌해 체력을 모두 소진했습니다.",
        ["The heart was broken!"] = "하트가 부서졌습니다!",
        ["Impaled by spikes."] = "가시에 찔렸습니다.",
        ["Hit by the boss's bomb."] = "보스의 폭탄에 피격되었습니다.",
        ["Hit by an enemy energy shot."] = "적의 에너지탄에 피격되었습니다.",
        ["Collided with the King Spider."] = "왕거미와 충돌했습니다.",
        ["Hit by a laser drone's beam."] = "레이저 드론의 레이저에 피격되었습니다.",
        // settings window
        ["Close"] = "닫기", ["General"] = "일반", ["Graphics"] = "그래픽", ["Sound"] = "소리", ["Keys"] = "키 변경",
        ["Coming soon"] = "준비 중", ["Language"] = "언어",
        ["Reset general settings"] = "일반 설정 초기화", ["Reset"] = "초기화",
        ["Reset general settings? The language goes back to English and every effect turns on."] = "일반 설정을 초기화할까요? 언어가 영어로 돌아가고 모든 효과가 켜집니다.",
        ["HIT FLASH"] = "맞은 적 번쩍임", ["HIT SQUASH"] = "맞은 적 찌그러짐", ["PLAYER SQUASH"] = "캐릭터 찌그러짐",
        ["JUMP DUST"] = "점프·착지 먼지", ["GUN RECOIL"] = "총 반동",
        ["Yes"] = "예", ["No"] = "아니오",
        // options window
        ["GENERAL"] = "일반", ["GRAPHICS"] = "그래픽", ["SOUND"] = "소리", ["CONTROLS"] = "조작", ["LANGUAGE"] = "언어",
        ["RESOLUTION"] = "해상도", ["FRAME RATE"] = "프레임 제한", ["V-SYNC"] = "수직 동기화", ["RESET GRAPHICS"] = "그래픽 초기화",
        ["UNLIMITED"] = "무제한", ["OFF"] = "끔", ["ON"] = "켬",
        ["BGM"] = "배경음", ["SFX"] = "효과음", ["UI SOUND"] = "UI 소리", ["FOOTSTEPS"] = "발소리", ["MUTE IN BACKGROUND"] = "백그라운드 음소거", ["RESET SOUND"] = "소리 초기화",
        ["MOVE LEFT"] = "왼쪽 이동", ["MOVE RIGHT"] = "오른쪽 이동", ["JUMP"] = "점프", ["DROP DOWN"] = "아래로 내려가기", ["FIRE"] = "사격",
        ["PRESS A KEY"] = "키를 누르세요",
        ["SUCCESS"] = "성공", ["STAGE CLEARED"] = "클리어 스테이지", ["ONE-GO TIME"] = "한 번에 깬 시간", ["TOTAL TIME"] = "총 플레이 시간", ["TIME"] = "시간", ["MAIN MENU"] = "메인 메뉴",
        ["EXIT OPEN"] = "출구 개방", ["KEY APPEARED"] = "열쇠 등장", ["LOCKED|notice"] = "잠김", ["CLEAR|notice"] = "클리어",
        ["CANCEL / MENU"] = "취소 / 메뉴", ["RESET KEY BINDINGS"] = "키 설정 초기화",
        ["Reset sound settings? Volumes go back to BGM 70, SFX 85, UI 60, footsteps 50, mute in background on."] = "소리 설정을 초기화할까요? 배경음 70, 효과음 85, UI 60, 발소리 50, 백그라운드 음소거 켬으로 돌아갑니다.",
        ["Reset key bindings to the defaults?"] = "키 설정을 기본값으로 되돌릴까요?",
        ["RESET GENERAL SETTINGS"] = "일반 설정 초기화", ["RESET"] = "초기화", ["BACK"] = "뒤로", ["APPLY"] = "적용",
        ["PAUSE"] = "일시정지", ["RESTART"] = "다시 시작", ["OPTIONS"] = "설정", ["EXIT|menu"] = "종료", ["CLOSE"] = "닫기", ["SETTINGS"] = "설정",
        ["GAME OVER"] = "게임 오버", ["CAUSE OF DEATH"] = "사망 원인", ["STAGE REACHED"] = "도달 스테이지", ["BEST STAGE"] = "최고 스테이지",
        ["Resolution"] = "해상도", ["Frame limit (VSync off)"] = "프레임 제한 (수직동기화 꺼짐)", ["Unlimited"] = "무제한",
        ["VSync"] = "수직동기화", ["On"] = "켜짐", ["Off"] = "꺼짐",
        ["Reset graphics settings"] = "그래픽 설정 초기화",
        ["Reset graphics settings? Resolution goes back to the display's, no frame limit, VSync on."] = "그래픽 설정을 초기화할까요? 해상도는 디스플레이 기본값, 프레임 제한 없음, 수직동기화 켜짐으로 돌아갑니다.",
    };
}
