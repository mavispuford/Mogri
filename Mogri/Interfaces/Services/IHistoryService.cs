using System.Collections.Generic;
using System.Threading.Tasks;
using Mogri.Models;

namespace Mogri.Interfaces.Services;

/// <summary>
/// Manages persisted generation history entries and their synchronization with cached images.
/// </summary>
public interface IHistoryService
{
    Task<bool> InitializeAsync();
    Task AddItemAsync(HistoryEntity entity);
    Task<IEnumerable<HistoryEntity>> SearchAsync(string query, int skip, int take, bool isHidden = false);
    Task SetItemsHiddenAsync(IEnumerable<HistoryEntity> items, bool isHidden);
    Task DeleteItemsAsync(IEnumerable<HistoryEntity> items);
}
