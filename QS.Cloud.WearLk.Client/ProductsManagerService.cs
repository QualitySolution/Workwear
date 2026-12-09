using System.Collections.Generic;
using System.Threading;
using QS.Cloud.Client;
using QS.Cloud.WearLk.Manage;


namespace QS.Cloud.WearLk.Client {
	public class ProductsManagerService : WearLkServiceBase {
		
		public ProductsManagerService(ISessionInfoProvider sessionInfoProvider) : base(sessionInfoProvider)
		{
		}
		
		#region Запросы
		
		public IList<Product> Products() => GetProducts(0, 0, string.Empty).Products;

		public ProductsResponse GetProducts(int page, int pageSize, string searchQuery,
			bool countOnly = false, CancellationToken cancellationToken = default)
		{
			var client = new ProductsManager.ProductsManagerClient(Channel);
			var request = new ProductsRequest {
				Page = page,
				PageSize = pageSize,
				SearchQuery = searchQuery ?? string.Empty,
				CountOnly = countOnly
			};
			return client.GetProducts(request, Headers, cancellationToken: cancellationToken);
		}
		
		public ProductResponse GetProduct(string catalogId)
		{
			var client = new ProductsManager.ProductsManagerClient(Channel);
			var request = new ProductRequest { CatalogId = catalogId };
			return client.GetProduct(request, Headers);
		}
		
		#endregion
		
		
	}
}
