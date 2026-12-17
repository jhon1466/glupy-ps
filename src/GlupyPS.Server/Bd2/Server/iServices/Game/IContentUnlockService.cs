using System.Threading.Tasks;

namespace Bd2.Server.iServices.Game;

public interface IContentUnlockService
{
	Task<ContentUnlockResult> UnlockIndependentContentAsync(long uid);
}
