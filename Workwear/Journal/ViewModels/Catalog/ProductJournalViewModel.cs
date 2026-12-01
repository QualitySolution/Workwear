using System.Collections.Generic;
using System.Threading;
using QS.Cloud.WearLk.Client;
using QS.Cloud.WearLk.Manage;
using QS.Dialog;
using QS.DomainModel.UoW;
using QS.Navigation;
using QS.Project.Journal;
using QS.Project.Journal.DataLoader;

namespace Workwear.Journal.ViewModels.Catalog {
	
	public class ProductJournalViewModel : JournalViewModelBase {
		private readonly ProductsManagerService productsManagerService;
		
		public ProductJournalViewModel(
			ProductsManagerService productsManagerService,
			IUnitOfWorkFactory unitOfWorkFactory,
			IInteractiveService interactiveService,
			INavigationManager navigation)
			: base(unitOfWorkFactory, interactiveService, navigation)
		{
			this.productsManagerService = productsManagerService;
			Title = "Каталог продукции";
			
			DataLoader = new AnyDataLoader<Product>(GetNodes, GetTotalCount);
		}
		
		private IList<Product> GetNodes(int page, int pageSize, CancellationToken token) =>
			productsManagerService.GetProducts(page, pageSize, SearchQuery, cancellationToken: token).Products;

		private int GetTotalCount(CancellationToken token) =>
			productsManagerService.GetProducts(0, 0, SearchQuery, countOnly: true, cancellationToken: token).TotalCount;

		private string SearchQuery =>
			Search.SearchValues != null ? string.Join(" ", Search.SearchValues) : null;
	}
}
