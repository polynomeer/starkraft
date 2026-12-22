using Samjae.Core;
using Samjae.Game;

namespace Samjae.Client;

/// <summary>Every sentence shown to the player, in one place for translation later.</summary>
public static class Texts
{
    public const string Help =
        "좌클릭·드래그 선택   우클릭 이동·공격·채집\n"
        + "M 이동   A 공격   P 순찰   H 정지   S 집결\n"
        + "B 본영   R 곳간   G 증류소   U·I·O 생산   L 연구\n"
        + "화살표·화면 끝·가운데 버튼 화면 이동   휠 확대\n"
        + "Space 일시정지   Esc 취소   F1 닫기";

    public static string ModeHint(ArmedMode mode, string? building) => mode switch
    {
        ArmedMode.None => "",
        ArmedMode.Move => "  |  이동할 곳을 클릭 (Esc 취소)",
        ArmedMode.Attack => "  |  공격할 곳이나 적을 클릭 (Esc 취소)",
        ArmedMode.Patrol => "  |  순찰할 곳을 클릭 (Esc 취소)",
        ArmedMode.Rally => "  |  집결할 곳을 클릭 (Esc 취소)",
        _ => $"  |  {Building(building)} 지을 곳을 클릭 (Esc 취소)",
    };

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

    private static string Building(string? id) => id switch
    {
        "hall" => "본영",
        "granary" => "곳간",
        "still" => "증류소",
        _ => id ?? "",
    };
}
