using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using Autofac;
using NHibernate;
using NHibernate.SqlCommand;
using NLog;
using QS.Dialog;
using QS.DomainModel.Entity;
using QS.DomainModel.UoW;
using QS.Navigation;
using QS.Permissions;
using QS.Project.Domain;
using QS.Project.Journal;
using QS.Report;
using QS.Report.ViewModels;
using QS.Services;
using QS.Validation;
using QS.ViewModels.Control.EEVM;
using QS.ViewModels.Dialog;
using QS.ViewModels.Extension;
using Workwear.Domain.Company;
using Workwear.Domain.Operations;
using Workwear.Domain.Stock;
using Workwear.Domain.Stock.Documents;
using Workwear.Domain.Users;
using workwear.Journal.Filter.ViewModels.Stock;
using Workwear.Journal.Filter.ViewModels.Stock;
using workwear.Journal.ViewModels.Company;
using workwear.Journal.ViewModels.Stock;
using Workwear.Journal.ViewModels.Stock;
using Workwear.Repository.Stock;
using Workwear.Models.Operations;
using Workwear.Tools.Barcodes;
using Workwear.Tools;
using Workwear.Tools.Features;
using Workwear.Tools.OverNorms;
using Workwear.Tools.OverNorms.Models;
using Workwear.ViewModels.ClothingService;
//FIXME нужен для вызова виджета
using Workwear.ViewModels.Postomats;

namespace Workwear.ViewModels.Stock.Documents
{
	public sealed class OverNormViewModel : PermittingEntityDialogViewModelBase<OverNorm>, IDialogDocumentation
	{
		private readonly IOverNormFactory overNormFactory;
		private readonly FeaturesService featuresService;
		private readonly IInteractiveService interactive;
		private static readonly Logger logger = LogManager.GetCurrentClassLogger();
		private Warehouse lastWarehouse;
		private readonly StockRepository stockRepository;
		private readonly BarcodeService barcodeService;
		
		public EntityEntryViewModel<Warehouse> EntryWarehouseViewModel { get; }

		#region IDialogDocumentation
		public string DocumentationUrl => DocHelper.GetDocUrl("stock-documents.html#over-norm-issue");
		public string ButtonTooltip => DocHelper.GetEntityDocTooltip(Entity.GetType());
		#endregion


		private OverNormModelBase overNormModel; 
		public OverNormModelBase OverNormModel { get => overNormModel; set => SetField(ref overNormModel, value); } 

		
		public OverNormViewModel(IEntityUoWBuilder uowBuilder,
			ILifetimeScope autofacScope, IUnitOfWorkFactory unitOfWorkFactory,
			INavigationManager navigation, IUserService userService,
			IOverNormFactory overNormFactory,
			StockRepository stockRepository,
			BarcodeService barcodeService,
			FeaturesService featuresService,
			BaseParameters baseParameters,
			ICurrentPermissionService permissionService,
			IInteractiveService interactive,
			IValidator validator = null,
			UnitOfWorkProvider unitOfWorkProvider = null
			) : base(uowBuilder, unitOfWorkFactory, navigation, permissionService, interactive, validator, unitOfWorkProvider) 
		{
			logger.Info("Создание вьюмодели документа переквалификации норм");
			
			if (autofacScope == null) throw new ArgumentNullException(nameof(autofacScope));
			this.stockRepository = stockRepository;
			this.barcodeService = barcodeService;
			this.overNormFactory = overNormFactory ?? throw new ArgumentNullException(nameof(overNormFactory));
			this.featuresService = featuresService ?? throw new ArgumentNullException(nameof(featuresService));
			this.interactive = interactive ?? throw new ArgumentNullException(nameof(interactive));
			if(baseParameters == null) throw new ArgumentNullException(nameof(baseParameters));
			
			SetDocumentDateProperty(e => e.Date);
			Validations.Clear();
			Validations.Add(new ValidationRequest(Entity, new ValidationContext(Entity, new Dictionary<object, object> {
				{ nameof(BaseParameters), baseParameters },
				{ nameof(StockRepository), stockRepository }
			})));

			if(Entity.Id > 0)
				PreloadDocument();
			
			var builder = new CommonEEVMBuilderFactory<OverNorm>(this, Entity, UoW, NavigationManager, autofacScope);
			EntryWarehouseViewModel = builder.ForProperty(x => x.Warehouse)
				.UseViewModelJournalAndAutocompleter<WarehouseJournalViewModel>()
				.UseViewModelDialog<WarehouseViewModel>()
				.Finish();
			EntryWarehouseViewModel.IsEditable = CanEdit;
			
			if (Entity.Id < 1) {
				Entity.Type = AvailableOverNormTypes.FirstOrDefault();
				Entity.CreatedbyUser = userService.GetCurrentUser();
				logger.Info("Создание нового документа ");
			}
			else {
				AutoDocNumber = String.IsNullOrWhiteSpace(Entity.DocNumber);
				logger.Info($"Открытие документа вдачи вне нормы ID:{Entity.Id}");
			}

			OverNormModel = overNormFactory.CreateModel(UoW, Entity.Type);
			
			if(Entity.Warehouse == null)
				Entity.Warehouse =
					stockRepository.GetDefaultWarehouse(featuresService, autofacScope.Resolve<IUserService>().CurrentUserId);
			lastWarehouse = Entity.Warehouse;
			
			Entity.PropertyChanged += Entity_PropertyChanged;
			Entity.Items.ContentChanged += CalculateTotal;
			CalculateTotal(null, null);
		}

		private void PreloadDocument() {
			var documentQuery = UoW.Session.QueryOver<OverNorm>()
				.Where(x => x.Id == Entity.Id)
				.Fetch(SelectMode.ChildFetch, x => x)
				.Fetch(SelectMode.Fetch, x => x.CreatedbyUser)
				.Fetch(SelectMode.Fetch, x => x.Warehouse)
				.Future();

			OverNormItem itemAlias = null;
			UoW.Session.QueryOver<OverNorm>()
				.Where(x => x.Id == Entity.Id)
				.Fetch(SelectMode.ChildFetch, x => x)
				.Left.JoinAlias(x => x.Items, () => itemAlias)
				.Fetch(SelectMode.Fetch, x => x.Items)
				.Fetch(SelectMode.Fetch, () => itemAlias.OverNormOperation)
				.Fetch(SelectMode.Fetch, () => itemAlias.OverNormOperation.Employee)
				.Fetch(SelectMode.Fetch, () => itemAlias.OverNormOperation.WarehouseOperation)
				.Fetch(SelectMode.Fetch, () => itemAlias.OverNormOperation.WarehouseOperation.Nomenclature)
				.Fetch(SelectMode.Fetch, () => itemAlias.OverNormOperation.WarehouseOperation.Nomenclature.Type)
				.Fetch(SelectMode.Fetch, () => itemAlias.OverNormOperation.WarehouseOperation.WearSize)
				.Fetch(SelectMode.Fetch, () => itemAlias.OverNormOperation.WarehouseOperation.Height)
				.Fetch(SelectMode.Fetch, () => itemAlias.OverNormOperation.WarehouseOperation.Owner)
				.Fetch(SelectMode.Fetch, () => itemAlias.OverNormOperation.SubstitutedIssueOperation)
				.Fetch(SelectMode.Fetch, () => itemAlias.OverNormOperation.SubstitutedIssueOperation.Nomenclature)
				.Fetch(SelectMode.Fetch, () => itemAlias.OverNormOperation.SubstitutedIssueOperation.Nomenclature.Type)
				.Fetch(SelectMode.Fetch, () => itemAlias.OverNormOperation.SubstitutedIssueOperation.ProtectionTools)
				.Future();

			OverNormOperation operationAlias = null;
			BarcodeOperation barcodeOperationAlias = null;
			UoW.Session.QueryOver(() => operationAlias)
				.JoinEntityAlias(
					() => itemAlias,
					() => itemAlias.OverNormOperation.Id == operationAlias.Id,
					JoinType.InnerJoin)
				.Left.JoinAlias(() => operationAlias.BarcodeOperations, () => barcodeOperationAlias)
				.Fetch(SelectMode.Fetch, () => operationAlias.BarcodeOperations)
				.Fetch(SelectMode.Fetch, () => barcodeOperationAlias.Barcode)
				.Where(() => itemAlias.Document.Id == Entity.Id)
				.Future();

			documentQuery.SingleOrDefault();
		}

		#region View Properties
		public bool CanAddItems => CanEdit && Entity.Warehouse != null && OverNormModel.Editable;
		public bool CanRemoveActiveItem => CanEdit && SelectedItem != null;
		public bool CanChoiceForActiveItem => CanEdit && SelectedItem != null;
		public bool SensitiveDocNumber => !AutoDocNumber;
		public bool CanChangeDocDate => CanEdit && PermissionService.ValidatePresetPermission("can_change_document_date");
		public IEnumerable<OverNormType> AvailableOverNormTypes =>
			Enum.GetValues(typeof(OverNormType))
				.Cast<OverNormType>()
				.Where(featuresService.AvailableOverNorm);
		public IEnumerable<object> HiddenOverNormTypes =>
			Enum.GetValues(typeof(OverNormType))
				.Cast<OverNormType>()
				.Where(type => !featuresService.AvailableOverNorm(type))
				.Cast<object>();
		
		public OverNormType DocType {
			get => Entity.Type;
			set {
				if (Entity.Type == value) 
					return;
				if(!featuresService.AvailableOverNorm(value))
					return;
				Entity.Type = value;
				Entity.Items.Clear();
				OverNormModel = overNormFactory.CreateModel(UoW, value);
			}
		}
		
		private string total;
		public string Total {
			get => total;
			set => SetField(ref total, value);
		}
		
		private bool autoDocNumber = true;
		[PropertyChangedAlso(nameof(DocNumber))]
		[PropertyChangedAlso(nameof(SensitiveDocNumber))]
		public bool AutoDocNumber { get => autoDocNumber; set => SetField(ref autoDocNumber, value); }
		public string DocNumber {
			get => AutoDocNumber ? (Entity.Id != 0 ? Entity.Id.ToString() : "авто" ) : Entity.DocNumber;
			set => Entity.DocNumber = (AutoDocNumber || value == "авто") ? null : value;
		}
		
		private OverNormItem selectedItem;
		[PropertyChangedAlso(nameof(CanRemoveActiveItem))]
		[PropertyChangedAlso(nameof(CanChoiceForActiveItem))]
		public OverNormItem SelectedItem {
			get => selectedItem;
			set => SetField(ref selectedItem, value);
		}
		#endregion
		
		private void CalculateTotal(object sender, EventArgs eventArgs)
		{
			Total = $"Позиций в документе: {Entity.Items.Count}  " +
			        $"Количество единиц: {Entity.Items.Sum(x => x.OverNormOperation.WarehouseOperation?.Amount)}";
		}

		private void Entity_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if(e.PropertyName != nameof(Entity.Warehouse) || Entity.Warehouse == lastWarehouse)
				return;

			if(Entity.Items.Any()) {
				if(interactive.Question("При изменении склада строки документа будут очищены. Продолжить?")) {
					Entity.Items.Clear();
				}
				else {
					Entity.Warehouse = lastWarehouse;
					return;
				}
			}

			lastWarehouse = Entity.Warehouse;
			OnPropertyChanged(nameof(CanAddItems));
			CalculateTotal(null, null);
		}
		
		#region Commands

		#region Substitute
		public void SelectEmployeeIssue() 
		{
			IPage<EmployeeBalanceJournalViewModel> selectJournal = 
				NavigationManager.OpenViewModel<EmployeeBalanceJournalViewModel>(this, OpenPageOptions.AsSlave);
			selectJournal.ViewModel.Filter.DateSensitive = false;
			selectJournal.ViewModel.Filter.CheckShowWriteoffVisible = false;
			selectJournal.ViewModel.Filter.Date = Entity.Date;
			selectJournal.ViewModel.Filter.EmployeeSensitive = true;
			selectJournal.ViewModel.Filter.AddAmount = AddedAmount.One;
			selectJournal.ViewModel.OnSelectResult += AddNomenclatureFromEmployee;
		}
		
		private void AddNomenclatureFromEmployee(object sender, JournalSelectedEventArgs e) 
		{
			IList<EmployeeIssueOperation> operations = 
				UoW.GetById<EmployeeIssueOperation>(e.GetSelectedObjects<EmployeeBalanceJournalNode>().Select(x => x.Id));

			foreach (EmployeeIssueOperation empOp in operations) {
				if (Entity.Items.Any(x => x.OverNormOperation.SubstitutedIssueOperation?.Id == empOp.Id)) 
					continue;
				Entity.AddItem(new OverNormOperation() { Employee = empOp.Employee, SubstitutedIssueOperation = empOp });
			}
		}
		#endregion

		#region Guest and Simple
		public void SelectEmployees()
		{
			IPage<EmployeeJournalViewModel> selectJournal = NavigationManager.OpenViewModel<EmployeeJournalViewModel>(this, OpenPageOptions.AsSlave);
			selectJournal.ViewModel.SelectionMode = JournalSelectionMode.Multiple;
			selectJournal.ViewModel.OnSelectResult += AddEmployees;
		}
		
		private void AddEmployees(object sender, JournalSelectedEventArgs e) 
		{
			IList<EmployeeCard> employees = 
				UoW.GetById<EmployeeCard>(e.GetSelectedObjects<EmployeeJournalNode>().Select(x => x.Id));
			foreach (EmployeeCard employee in employees) 
				Entity.AddItem(new OverNormOperation() { Employee = employee });
		}
		#endregion
		
		/// <summary>
		/// Выбор из складских остатков для выдачи вне нормы на конкретного сотрудника
		/// </summary>
		/// <param name="item"></param>
		public void SelectNomenclature(OverNormItem item)
		{
			IPage<StockBalanceJournalViewModel> selectJournal = NavigationManager.OpenViewModel<StockBalanceJournalViewModel>
				(this,
				OpenPageOptions.AsSlave,
				addingRegistrations: builder => {
					builder.RegisterInstance<Action<StockBalanceFilterViewModel>>(
						filter => {
							filter.ShowNegativeBalance = false;
							filter.CanChooseAmount = OverNormModel.CanUseWithoutBarcodes;
							filter.AddAmount = AddedAmount.One;
							filter.Warehouse = Entity.Warehouse;
							filter.SensetiveWarehouse = false;
							filter.ItemsType = item.OverNormOperation?.SubstitutedIssueOperation?.Nomenclature?.Type;
						});
				});
			selectJournal.Tag = item;
			selectJournal.ViewModel.SelectionMode = JournalSelectionMode.Single;
            selectJournal.ViewModel.OnSelectResult += AddNomenclature;
		}
		public void AddNomenclature(object sender, JournalSelectedEventArgs e) {
			StockBalanceJournalNode node = e.GetSelectedObjects<StockBalanceJournalNode>().First();
			if(node.BarcodeCount == 0 && !OverNormModel.CanUseWithoutBarcodes) {
				interactive.ShowMessage(ImportanceLevel.Warning, "Нельзя выбрать позицию без штрихкода.");
				return;
			}
			if(node.UseBarcode && node.BarcodeCount == 0) {
				interactive.ShowMessage(ImportanceLevel.Warning,
					"Эта номенклатура не может быть выдана без штрихкода. Сначала промаркируйте её с помощью документа «Маркировка».");
				return;
			}

			StockPosition stockPosition = node.GetStockPosition(UoW);
			IPage page = NavigationManager.FindPage((StockBalanceJournalViewModel)sender);
			OverNormItem item = (OverNormItem)page.Tag;

			if(node.BarcodeCount > 0) {
				IPage<BarcodeJournalViewModel> barcodeJournal =
					NavigationManager.OpenViewModel<BarcodeJournalViewModel>(
						this,
						OpenPageOptions.AsSlave,
						addingRegistrations: builder => {
							builder.RegisterInstance<Action<BarcodeJournalFilterViewModel>>(filter => {
								filter.CanUseFilter = false;
								filter.Warehouse = Entity.Warehouse;
								filter.StockPosition = stockPosition;
							});
						}

					);
				barcodeJournal.ViewModel.SelectionMode = JournalSelectionMode.Multiple;
				barcodeJournal.ViewModel.OnSelectResult += (s, args) => AddWithBarcode(s, args, item);
			}
			else {
				var selectVM = sender as StockBalanceJournalViewModel;
				var addedAmount = selectVM.Filter.AddAmount;
				if(!ValidateSubstituteItemsType(item, stockPosition.Nomenclature))
					return;
				var addedParam = new OverNormParam(
					item.Employee,
					stockPosition.Nomenclature,
					addedAmount == AddedAmount.All ? node.Amount : 1,
					stockPosition.WearSize,
					stockPosition.Height,
					item.OverNormOperation?.SubstitutedIssueOperation,
					wearPercent: stockPosition.WearPercent,
					owner: stockPosition.Owner);
				OverNormModel.UseBarcodes = false;
				AddOrUpdateItem(item, addedParam).MaxAmount = node.Amount;
			}
		}

		private void AddWithBarcode(object sender, JournalSelectedEventArgs e, OverNormItem item) {
			IList<BarcodeJournalNode> barcodeNodes = e.GetSelectedObjects<BarcodeJournalNode>();
			BarcodeOperation barcodeOperationAlias = null;
			IList<Barcode> barcodes = UoW.Session.QueryOver<Barcode>()
				.WhereRestrictionOn(x => x.Id).IsIn(barcodeNodes.Select(x => x.Id).ToArray())
				.Left.JoinAlias(x => x.BarcodeOperations, () => barcodeOperationAlias)
				.Fetch(SelectMode.Fetch, x => x.BarcodeOperations)
				.List()
				.Distinct()
				.ToList();
			var documentBarcodeIds = new HashSet<int>(Entity.Items
				.Where(x => x != item)
				.SelectMany(x => x.OverNormOperation?.BarcodeOperations ?? Enumerable.Empty<BarcodeOperation>())
				.Where(x => x.Barcode != null)
				.Select(x => x.Barcode.Id));
			var skippedBarcodes = barcodes
				.Where(x => documentBarcodeIds.Contains(x.Id))
				.ToList();

			if(skippedBarcodes.Any()) {
				interactive.ShowMessage(
					ImportanceLevel.Warning,
					"Следующие штрихкоды не были добавлены в документ, потому что они уже есть в других строках:\n"
					+ string.Join("\n", skippedBarcodes.Select(x => x.Title)));
			}

			var addedItems = barcodes
				.Where(x => !documentBarcodeIds.Contains(x.Id))
				.GroupBy(b => new { b.Nomenclature, b.Size, b.Height })
				.ToList();
			if(!addedItems.Any())
				return;

			if(addedItems.Count == 1) {
				var addedItem = addedItems.First();
				if(!ValidateSubstituteItemsType(item, addedItem.Key.Nomenclature))
					return;

				var lastWarehouseOperation = addedItem.First().LastOperation.WarehouseOperation;
				var addedParam = new OverNormParam(
					item.Employee,
					addedItem.Key.Nomenclature,
					addedItem.Count(),
					addedItem.Key.Size,
					addedItem.Key.Height,
					item.OverNormOperation?.SubstitutedIssueOperation,
					addedItem.ToList(),
					wearPercent: lastWarehouseOperation.WearPercent,
					owner: lastWarehouseOperation.Owner);
				OverNormModel.UseBarcodes = addedParam.Barcodes.Any();
				AddOrUpdateItem(item, addedParam);
			}
			else
				throw new NotImplementedException("Выбраны несколько разных складских позиций. Нужно добавлять строки, пока это реализовано.");
		}

		public void DeleteItem(OverNormItem item) {
			Entity.DeleteItem(item);
		}

		public void DeleteBarcodeFromItem(OverNormItem item, Barcode barcode) {
			if (item.OverNormOperation.BarcodeOperations.Count == 1) {
				DeleteItem(item);
				return;
			}

			var barcodeOperation = item.OverNormOperation.BarcodeOperations
				.FirstOrDefault(x => x.Barcode == barcode || x.Barcode.Id > 0 && x.Barcode.Id == barcode.Id);
			if(barcodeOperation != null) {
				barcodeOperation.Barcode?.BarcodeOperations.Remove(barcodeOperation);
				item.OverNormOperation.BarcodeOperations.Remove(barcodeOperation);
			}
		} 
		
		private OverNormItem AddOrUpdateItem(OverNormItem item, OverNormParam param) {
			OverNormModel.UpdateOperation(item, param);
			return item;
		}
		
		public void AddFromScan() {
			//Здесь зануления других моделей обязательно чтобы их не создавал DI
			NavigationManager.OpenViewModelTypedArgs<ClothingAddViewModel>(
				this,
				new[] { typeof(PostomatDocumentViewModel), typeof(OverNormViewModel), typeof(ReturnViewModel), typeof(WriteOffViewModel), typeof(WarehouseTransferViewModel), typeof(bool) },
				new object[] { null, this, null, null, null, OverNormModel.CanUseWithoutBarcodes });
		}

		public IList<StockBalance> GetUnmarkedBalances(Nomenclature nomenclature) {
			var unmarkedOperations = Entity.Items.Select(x => x.OverNormOperation)
				.Where(x => x?.WarehouseOperation != null && !x.BarcodeOperations.Any())
				.Select(x => x.WarehouseOperation).ToList();
			var balances = stockRepository.StockBalances(Entity.Warehouse, new[] { nomenclature }, Entity.Date.Date,
				unmarkedOperations, UoW);
			return balances.Where(x => x.Amount > 0).Select(x => {
				var position = x.StockPosition;
				var marked = barcodeService.CountBarcodesOnWarehouse(UoW, position, Entity.Warehouse, Entity.Date);
				var inDocument = unmarkedOperations.Where(o => position.Equals(o.StockPosition)).Sum(o => o.Amount);
				return new StockBalance(position, x.Amount - marked - inDocument);
			}).Where(x => x.Amount > 0).ToList();
		}

		public void AddUnmarked(OverNormItem item, StockBalance balance, int amount) {
			var position = balance.Position;
			if(!OverNormModel.CanUseWithoutBarcodes || position.Nomenclature.UseBarcode)
				return;
			var targetItem = item.OverNormOperation.WarehouseOperation == null ? item :
				Entity.AddItem(new OverNormOperation { Employee = item.Employee });
			var param = new OverNormParam(item.Employee, position.Nomenclature, amount, position.WearSize,
				position.Height, wearPercent: position.WearPercent, owner: position.Owner);
			OverNormModel.UseBarcodes = false;
			AddOrUpdateItem(targetItem, param).MaxAmount = balance.Amount;
		}

		public string ValidateBarcodeForScan(Barcode barcode) {
			if(barcode == null)
				return null;
			//перезагружаем его в UoW документа.
			barcode = UoW.GetById<Barcode>(barcode.Id);

			var lastWarehouseOperation = barcode.BarcodeOperations.Any() ? barcode.LastOperation.WarehouseOperation : null;
			if(lastWarehouseOperation?.ReceiptWarehouse?.Id != Entity.Warehouse?.Id)
				return $"{barcode.Title} сейчас не числится на {Entity.Warehouse?.Name}.";

			if(SelectedItem != null && !IsSubstituteItemsTypeMatch(SelectedItem, barcode.Nomenclature))
				return $"{barcode.Title} относится к другой группе номенклатур, чем заменяемая вещь сотрудника.";

			bool alreadyInDocument = Entity.Items
				.SelectMany(x => x.OverNormOperation?.BarcodeOperations ?? Enumerable.Empty<BarcodeOperation>())
				.Any(x => x.Barcode?.Id == barcode.Id);
			if(alreadyInDocument)
				return $"{barcode.Title} уже добавлен в документ.";

			return null;
		}

		public void AddBarcode(OverNormItem item, Barcode barcode) {
			if(item == null || barcode == null)
				return;

			barcode = UoW.GetById<Barcode>(barcode.Id);
			var lastWarehouseOperation = barcode.LastOperation.WarehouseOperation;
			if(!ValidateSubstituteItemsType(item, barcode.Nomenclature))
				return;

			var targetItem = item.OverNormOperation?.WarehouseOperation == null ? item :
					Entity.AddItem(new OverNormOperation { Employee = item.Employee, SubstitutedIssueOperation = item.OverNormOperation?.SubstitutedIssueOperation });
			var addedParam = new OverNormParam(
				targetItem.Employee,
				barcode.Nomenclature,
				1,
				barcode.Size,
				barcode.Height,
				targetItem.OverNormOperation?.SubstitutedIssueOperation,
				new List<Barcode> { barcode },
				wearPercent: lastWarehouseOperation.WearPercent,
				owner: lastWarehouseOperation.Owner);
			OverNormModel.UseBarcodes = true;
			AddOrUpdateItem(targetItem, addedParam);
		}

		private bool ValidateSubstituteItemsType(OverNormItem item, Nomenclature nomenclature) {
			if(IsSubstituteItemsTypeMatch(item, nomenclature))
				return true;

			interactive.ShowMessage(
				ImportanceLevel.Warning,
				"Группа номенклатур подменных вещей не соответствует заменяемой у сотрудника.");
			return false;
		}

		private bool IsSubstituteItemsTypeMatch(OverNormItem item, Nomenclature nomenclature) {
			var substitutedNomenclature = item?.OverNormOperation?.SubstitutedIssueOperation?.Nomenclature;
			return substitutedNomenclature == null
				|| nomenclature?.Type?.Id == substitutedNomenclature.Type?.Id;
		}
		#endregion

		#region Save
		public override bool Save() 
		{
			logger.Info("Запись документа  вдачи вне нормы...");
			
			if (!Validate()) {
				logger.Warn("Валидация не пройдена, сохранение отменено.");
				return false;
			}
			logger.Info("Валидация пройдена.");

			logger.Info("Обновление складских операций...");
			foreach(OverNormItem item in Entity.Items) {
				item.OverNormOperation.WarehouseOperation.OperationTime = Entity.Date;
				UoW.Save(item.OverNormOperation.WarehouseOperation);
				
				item.OverNormOperation.OperationTime = Entity.Date;
				UoW.Save(item.OverNormOperation);
				
				foreach(BarcodeOperation bo in item.OverNormOperation.BarcodeOperations) 
                    UoW.Save(bo);
			}
			
			bool result = base.Save();
			if(result)
				logger.Info("Документ вдачи вне нормы.");
			else
				logger.Warn("Ошибка при сохранении документа.");
			return result;
		}
		#endregion

		#region Печать
		public void Print()
		{
			if(UoW.HasChanges && !interactive.Question("Перед печатью документ будет сохранён. Продолжить?"))
				return;
			if(!Save())
				return;

			var reportInfo = new ReportInfo {
				Title = $"Выдача вне нормы №{Entity.DocNumber ?? Entity.Id.ToString()}",
				Identifier = "Documents.OverNorm",
				Parameters = new Dictionary<string, object> {
					{ "id", Entity.Id },
				}
			};
			NavigationManager.OpenViewModel<RdlViewerViewModel, ReportInfo>(this, reportInfo);
		}
		#endregion
		
	}
}
