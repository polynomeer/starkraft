using Samjae.Core;
using Samjae.Game;

namespace Samjae.Client;

/// <summary>Every sentence shown to the player, in one place for translation later.</summary>
public static class Texts
{
    public const string Ore = "귀화석";
    public const string Gas = "산기";

    public const string Help =
        "좌클릭·드래그  선택        우클릭  이동·공격·채집\n"
        + "Shift  예약·추가 선택      Ctrl+우클릭  공격 이동\n"
        + "M 이동   A 공격   P 순찰   H 정지   S 집결\n"
        + "B·R·G 건설   U·I·O 생산   L 연구   X·T·Y 취소\n"
        + "화살표·화면 끝·가운데 버튼  화면 이동        휠  확대\n"
        + "0 처음 화면   Home 선택한 곳   End 우리 편\n"
        + "Space 일시정지   [ ] 빠르기   F5 다시 시작   Tab 디버그 정보";

    public static string ModeHint(ArmedMode mode, string? building) => mode switch
    {
        ArmedMode.None => "",
        ArmedMode.Move => "이동할 곳을 클릭 · Esc 취소",
        ArmedMode.Attack => "공격할 곳이나 적을 클릭 · Esc 취소",
        ArmedMode.Patrol => "순찰할 곳을 클릭 · Esc 취소",
        ArmedMode.Rally => "집결할 곳을 클릭 · Esc 취소",
        _ => $"{Entity(building ?? "")} 지을 곳을 클릭 · Esc 취소",
    };

    /// <summary>The hint line for a button: why it is dimmed, or else its price.</summary>
    public static string Hint(PanelButton button)
    {
        string name = Name(button.Action);
        string price = (button.Ore > 0 ? $" · {Ore} {button.Ore}" : "") + (button.Gas > 0 ? $" · {Gas} {button.Gas}" : "");
        return name + price + (button.Blocked == InputNotice.None ? "" : " · " + Of(button.Blocked));
    }

    public static string Name(GameAction action) => action switch
    {
        GameAction.ArmMove => "이동",
        GameAction.ArmAttack => "공격",
        GameAction.ArmPatrol => "순찰",
        GameAction.ArmRally => "집결",
        GameAction.Hold => "정지",
        GameAction.ArmBuild build => Entity(build.TypeId),
        GameAction.Train train => Entity(train.TypeId),
        GameAction.Research research => Entity(research.TechId),
        GameAction.CancelBuild => "건설 취소",
        GameAction.CancelTrain => "생산 취소",
        GameAction.CancelResearch => "연구 취소",
        GameAction.Escape => "취소",
        _ => "",
    };

    public static string Key(string? key) => key == "Escape" ? "Esc" : key ?? "";

    public static string Entity(string id) => id switch
    {
        "artisan" => "공방 일꾼",
        "gunner" => "화승총수",
        "brute" => "방망이 장사",
        "hall" => "관상감 본청",
        "granary" => "곳간",
        "still" => "산기 증류소",
        "advanced_training" => "상급 훈련",
        _ => id,
    };

    public static string Of(Activity activity) => activity switch
    {
        Activity.Moving => "이동 중",
        Activity.Attacking => "공격 중",
        Activity.Patrolling => "순찰 중",
        Activity.Holding => "정지",
        Activity.Casting => "기술 사용 중",
        Activity.Gathering => "채집 중",
        Activity.Carrying => "자원 나르는 중",
        Activity.Building => "건설 중",
        Activity.UnderConstruction => "짓는 중",
        Activity.Producing => "생산 중",
        Activity.Researching => "연구 중",
        _ => "대기 중",
    };

    public static string Status(MatchSession session, InputController input)
    {
        string state = session.Simulation.World.MatchEnded ? "경기 종료"
            : input.PauseOverlayOpen ? "메뉴"
            : session.Paused ? "일시정지"
            : "진행 중";
        return session.SpeedPercent == 100 ? state : $"{state} · {session.SpeedPercent / 100.0:0.#}배속";
    }

    public static string Of(InputNotice notice) => notice switch
    {
        InputNotice.SelectUnitsFirst => "먼저 유닛을 선택하세요",
        InputNotice.SelectRallyBuilding => "집결점을 정할 건물을 선택하세요",
        InputNotice.SelectProducer => "생산할 수 있는 건물을 선택하세요",
        InputNotice.NothingToCancel => "취소할 것이 없습니다",
        InputNotice.InvalidAttackTarget => "아군은 공격할 수 없습니다",
        InputNotice.InvalidBuildPlacement => "여기에는 지을 수 없습니다",
        InputNotice.PlaceBuildInMainView => "건물은 큰 화면에서 놓으세요",
        InputNotice.OutsideMap => "맵 밖입니다",
        InputNotice.NotEnoughResources => "자원이 부족합니다",
        InputNotice.MissingRequirement => "필요한 건물이나 연구가 없습니다",
        InputNotice.QueueFull => "대기열이 가득 찼습니다",
        InputNotice.AlreadyResearched => "이미 연구했습니다",
        _ => "",
    };

    public static string Of(CommandResult result) => result.Detail switch
    {
        nameof(BuildFailure.InsufficientResources) => "자원이 부족합니다",
        nameof(BuildFailure.InvalidPlacement) => "여기에는 지을 수 없습니다",
        nameof(BuildFailure.MissingTech) => "필요한 건물이나 연구가 없습니다",
        nameof(TrainFailure.QueueFull) => "대기열이 가득 찼습니다",
        nameof(ResearchFailure.AlreadyUnlocked) => "이미 연구했습니다",
        _ => $"명령을 실행할 수 없습니다 ({result.Rejection})",
    };
}
