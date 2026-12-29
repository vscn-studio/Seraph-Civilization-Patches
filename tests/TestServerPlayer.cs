using Vintagestory.API.Common;
using Vintagestory.API.Server;

// DispatchProxy cannot implement IPlayer's internal members on 1.22.7.
internal sealed class TestServerPlayer : Vintagestory.Server.ServerPlayer, IServerPlayer
{
    private TestServerPlayer() : base(null!, null!) { }
    public new EntityPlayer Entity { get; set; } = null!;
    public new string PlayerUID { get; set; } = null!;
    public string? Language;
    public new string LanguageCode => Language ?? "en";
    public System.Func<string, bool>? PrivilegeCheck;
    public new bool HasPrivilege(string privilege) => PrivilegeCheck?.Invoke(privilege) == true;
    public new IWorldPlayerData WorldData { get; set; } = null!;
    public new IPlayerInventoryManager InventoryManager { get; set; } = null!;
    public string? Error, ErrorMessage;
    public new void SendIngameError(string code, string message = null!, params object[] args) => (Error, ErrorMessage) = (code, message);
}
