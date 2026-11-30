using System.Collections.Generic;
using System;
using System.Linq;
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
		private IList<Product> products;
		
		public ProductJournalViewModel(
			ProductsManagerService productsManagerService,
			IUnitOfWorkFactory unitOfWorkFactory,
			IInteractiveService interactiveService,
			INavigationManager navigation)
			: base(unitOfWorkFactory, interactiveService, navigation)
		{
			this.productsManagerService = productsManagerService;
			Title = "Каталог продукции";
			
			DataLoader = new AnyDataLoader<Product>(GetNodes);
		}
		
		private IList<Product> GetNodes(CancellationToken token) {
			if(products == null) //пока каталог не огромный грузим при старте
				products = productsManagerService.Products();

			var terms = Search.SearchValues;
			if(terms == null || terms.Length == 0)
				return products;
			return products.Where(product => terms.All(term =>
				product.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
				product.CatalogId.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
		}
	}
}
