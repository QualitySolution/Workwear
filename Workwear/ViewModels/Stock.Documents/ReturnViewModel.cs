using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using Autofac;
using Gamma.Utilities;
using NHibernate;
using NHibernate.Criterion;
using QS.Dialog;
using QS.DomainModel.Entity;
using QS.DomainModel.UoW;
using QS.Extensions.Observable.Collections.List;
using QS.Navigation;
using QS.Permissions;
using QS.Project.Domain;
using QS.Project.Journal;
using QS.Project.Services;
using QS.Report;
using QS.Report.ViewModels;
using QS.Services;
using QS.Validation;
using QS.ViewModels.Control.EEVM;
using QS.ViewModels.Dialog;
using QS.ViewModels.Extension;
using Workwear.Domain.ClothingService;
using Workwear.Domain.Company;
using Workwear.Domain.Operations;
using Workwear.Domain.Regulations;
using Workwear.Domain.Stock;
using Workwear.Domain.Stock.Documents;
using Workwear.ViewModels.ClothingService;
using Workwear.ViewModels.Postomats;
using workwear.Journal.Filter.ViewModels.Company;
using workwear.Journal.ViewModels.ClothingService;
using Workwear.Journal.Filter.ViewModels.Regulations;
using Workwear.Journal.Filter.ViewModels.Stock;
using Workwear.Journal.ViewModels.Stock;
using workwear.Journal.ViewModels.Company;
using workwear.Journal.ViewModels.Regulations;
using workwear.Journal.ViewModels.Stock;
using Workwear.Models.Operations;
using Workwear.Repository.Operations;
using Workwear.Repository.Regulations;
using Workwear.Repository.Stock;
using Workwear.Tools;
using Workwear.Tools.Features;

namespace Workwear.ViewModels.Stock.Documents {
	public class ReturnViewModel  : PermittingEntityDialogViewModelBase<Return>, IDialogDocumentation {
		#region Конструктор

		public ReturnViewModel(
			IEntityUoWBuilder uowBuilder,
			IUnitOfWorkFactory unitOfWorkFactory,
			INavigationManager navigation,
			ILifetimeScope autofacScope,
			IUserService userService,
			EmployeeIssueModel issueModel, 
			StockRepository stockRepository,
			IInteractiveService interactiveService,
			DutyNormRepository dutyNormRepository,
			OverNormOperationRepository overNormOperationRepository,
			EmployeeIssueRepository employeeIssueRepository,
			BarcodeOperationRepository barcodeOperationRepository,
			BarcodeRepository barcodeRepository,
			ICurrentPermissionService permissionService,
			IDeleteEntityService deleteService,
			IValidator validator = null,
			UnitOfWorkProvider unitOfWorkProvider = null,
			EmployeeCard employee = null,
			Warehouse warehouse = null,
			DutyNorm dutyNorm = null
			) : base(uowBuilder, unitOfWorkFactory, navigation, permissionService, interactiveService, validator, unitOfWorkProvider)
		{
			this.userService = userService ?? throw new ArgumentNullException(nameof(userService));
			this.issueModel = issueModel ?? throw new ArgumentNullException(nameof(issueModel));
			this.interactiveService = interactiveService;
			this.dutyNormRepository=dutyNormRepository ?? throw new ArgumentNullException(nameof(dutyNormRepository));
			this.overNormOperationRepository = overNormOperationRepository ?? throw new ArgumentNullException(nameof(overNormOperationRepository));
			this.employeeIssueRepository = employeeIssueRepository ?? throw new ArgumentNullException(nameof(employeeIssueRepository));
			this.barcodeOperationRepository = barcodeOperationRepository ?? throw new ArgumentNullException(nameof(barcodeOperationRepository));
			this.barcodeRepository = barcodeRepository ?? throw new ArgumentNullException(nameof(barcodeRepository));
			this.deleteService = deleteService ?? throw new ArgumentNullException(nameof(deleteService));
			DutyNorm = UoW.GetInSession(dutyNorm);
			featuresService = autofacScope.Resolve<FeaturesService>();
			SetDocumentDateProperty(e => e.Date);
			
			if(featuresService.Available(WorkwearFeature.Owners))
				owners = UoW.GetAll<Owner>().ToList();
			if(Entity.Id == 0) {
				logger.Info("Создание Нового документа выдачи");
				Entity.CreatedbyUser = userService.GetCurrentUser();
				EmployeeCard = UoW.GetInSession(employee);
				Entity.Warehouse = UoW.GetInSession(warehouse) ?? stockRepository.GetDefaultWarehouse(featuresService, userService.CurrentUserId);
			} 
			else 
				AutoDocNumber = String.IsNullOrWhiteSpace(Entity.DocNumber);
			var entryBuilder = new CommonEEVMBuilderFactory<Return>(this, Entity, UoW, navigation, autofacScope);
			
			WarehouseEntryViewModel = entryBuilder.ForProperty(x => x.Warehouse)
				.UseViewModelJournalAndAutocompleter<WarehouseJournalViewModel>()
				.UseViewModelDialog<WarehouseViewModel>()
				.Finish();
			WarehouseEntryViewModel.IsEditable = CanEdit;

			CalculateTotal();
		}

		#endregion

		#region IDialogDocumentation
		public string DocumentationUrl => DocHelper.GetDocUrl("stock-documents.html#employee-return");
		public string ButtonTooltip => DocHelper.GetEntityDocTooltip(Entity.GetType());
		#endregion

		#region Проброс свойств документа
		public virtual UserBase DocCreatedbyUser => Entity.CreatedbyUser;
		public virtual string DocComment { get => Entity.Comment; set => Entity.Comment = value;}
		public virtual IObservableList<ReturnItem> Items => Entity.Items;
		#endregion

		#region Свойства ViewModel
		private readonly FeaturesService featuresService;
		private static readonly NLog.Logger logger = NLog.LogManager.GetCurrentClassLogger ();
		public readonly EntityEntryViewModel<Warehouse> WarehouseEntryViewModel;
		private readonly IUserService userService;
		private readonly EmployeeIssueModel issueModel;
		private readonly IInteractiveService interactiveService;
		private readonly DutyNormRepository dutyNormRepository;
		private readonly OverNormOperationRepository overNormOperationRepository;
		private readonly EmployeeIssueRepository employeeIssueRepository;
		private readonly BarcodeOperationRepository barcodeOperationRepository;
		private readonly BarcodeRepository barcodeRepository;
		private readonly IDeleteEntityService deleteService;

		private List<Owner> owners = new List<Owner>();
		public List<Owner> Owners => owners;
		
		private ReturnItem selectedItem;
		[PropertyChangedAlso(nameof(CanRemoveItem))]
		[PropertyChangedAlso(nameof(CanSetNomenclature))]
		public virtual ReturnItem SelectedItem {
			get => selectedItem;
			set => SetField(ref selectedItem, value);
		}
		
		private string total;
		public string Total {
			get => total;
			set => SetField(ref total, value);
		}
		public EmployeeCard EmployeeCard { get; }
		public DutyNorm DutyNorm { get; }

		#endregion 
		
		#region Свойства для View
		public bool CanChangeDocDate => CanEdit && PermissionService.ValidatePresetPermission("can_change_document_date");
		public virtual bool CanAddEmployee => CanEdit;
		public virtual bool CanAddDutyNorms => CanEdit;
		public virtual bool CanAddOverNorm => CanEdit && featuresService.Available(WorkwearFeature.OverNorm);
		public virtual bool CanAddClaim => CanEdit;
		public virtual bool CanRemoveItem => CanEdit && SelectedItem != null;
		public virtual bool CanSetNomenclature => CanEdit && SelectedItem != null;
		public virtual bool OwnersVisible => featuresService.Available(WorkwearFeature.Owners);
		public virtual bool WarehouseVisible => featuresService.Available(WorkwearFeature.Warehouses);
		public virtual bool BarcodesVisible => featuresService.Available(WorkwearFeature.Barcodes);
		public virtual bool ClaimVisible => featuresService.Available(WorkwearFeature.ClothingService);
		public bool SensitiveDocNumber => CanEdit && !AutoDocNumber;
		
		private bool autoDocNumber = true;
		[PropertyChangedAlso(nameof(DocNumberText))]
		[PropertyChangedAlso(nameof(SensitiveDocNumber))]
		public bool AutoDocNumber {
			get => autoDocNumber;
			set => SetField(ref autoDocNumber, value);
		}

		public string DocNumberText {
			get => AutoDocNumber ? (Entity.Id == 0 ? "авто" : Entity.Id.ToString()) : Entity.DocNumberText;
			set { 
				if(!AutoDocNumber) 
					Entity.DocNumber = value; 
			}
		}
		#endregion

		#region Журналы и диалог сканирования

		public void AddFromEmployee() {
			NavigationManager.OpenViewModel<EmployeeBalanceJournalViewModel, EmployeeCard>(
				this,
				EmployeeCard,
				OpenPageOptions.AsSlave,
				configureViewModel: journal => journal.OnSelectResult += (sender, e) => AddFromDictionary(
					e.GetSelectedObjects<EmployeeBalanceJournalNode>().ToDictionary(node => node.Id, node => node.Balance)),
				addingRegistrations: builder => builder.RegisterInstance<Action<EmployeeBalanceFilterViewModel>>(filter => {
					filter.DateSensitive = false;
					filter.CheckShowWriteoffVisible = false;
					filter.EmployeeSensitive = true;
					filter.Date = Entity.Date;
					filter.CanChooseAmount = false;
				}));
		}

		public void AddFromDutyNorm() {
			NavigationManager.OpenViewModel<DutyNormBalanceJournalViewModel>(
				this, OpenPageOptions.AsSlave,
				configureViewModel: journal => journal.OnSelectResult += (sender, e) => AddFromDictionaryDutyNorm(
					e.GetSelectedObjects<DutyNormBalanceJournalNode>().ToDictionary(node => node.Id, node => node.Balance)),
				addingRegistrations: builder => builder.RegisterInstance<Action<DutyNormBalanceFilterViewModel>>(filter => {
					filter.DateSensitive = false;
					filter.DutyNorm = DutyNorm;
					filter.DutyNormSensitive = DutyNorm == null;
					filter.Date = Entity.Date;
				}));
		}

		public void AddFromOverNorm() {
			NavigationManager.OpenViewModel<OverNormIssuedJournalViewModel, EmployeeCard>(
				this, EmployeeCard, OpenPageOptions.AsSlave,
				configureViewModel: journal => journal.OnSelectResult += (sender, e) => AddFromOverNormNodes(
					e.GetSelectedObjects<OverNormIssuedJournalNode>()));
		}

		public void AddFromClaim() {
			NavigationManager.OpenViewModel<ClaimsJournalViewModel>(
				this, OpenPageOptions.AsSlave,
				configureViewModel: journal => {
					journal.Filter.ShowClosed = false;
					journal.Filter.SensitiveShowClosed = false;
					journal.SelectionMode = JournalSelectionMode.Multiple;
					journal.OnSelectResult += (sender, e) => AddFromClaimNodes(
						e.GetSelectedObjects<ClaimsJournalNode>().Select(node => node.Id));
				});
		}

		public void AddFromClaimNodes(IEnumerable<int> claimIds) =>
			AddClaims(LoadClaims(claimIds));

		public void AddFromScan() {
			//Здесь зануления других моделей обязательно чтобы их не создавал DI
			NavigationManager.OpenViewModelTypedArgs<ClothingAddViewModel>(
				this,
				new[] { typeof(PostomatDocumentViewModel), typeof(OverNormViewModel), typeof(ReturnViewModel), typeof(WriteOffViewModel), typeof(WarehouseTransferViewModel) },
				new object[] { null, null, this, null, null });
		}

		#endregion

		#region Обработка сканирования

		public void AddItems(IEnumerable<ServiceClaim> claims) =>
			AddClaims(LoadClaims(claims.Select(c => c.Id)));

		public string ValidateBarcodeForScan(Barcode barcode) {
			if(barcode == null)
				return null;
			barcode = UoW.GetById<Barcode>(barcode.Id);
			if(Entity.FindItemByBarcode(barcode) != null)
				return $"{barcode.Title}: метка уже добавлена в этот документ.";
			var lastOperation = barcodeRepository.GetLastOperationAt(barcode, Entity.Date);
			if(lastOperation?.CurrentEmployee == null && lastOperation?.CurrentDutyNorm == null)
				return $"{barcode.Title} на {Entity.Date:d} не числится ни за сотрудником, ни за дежурной нормой.";
			return null;
		}

		public void AddBarcode(Barcode barcode) {
			barcode = UoW.GetById<Barcode>(barcode.Id);
			var lastOperation = barcodeRepository.GetLastOperationAt(barcode, Entity.Date);

			if(lastOperation?.CurrentEmployee != null && lastOperation.EmployeeIssueOperation != null)
				AddOrExtendItem(barcode,
					i => i.ReturnFrom == ReturnFrom.Employee && DomainHelper.EqualDomainObjects(i.IssuedEmployeeOnOperation, lastOperation.EmployeeIssueOperation),
					() => Entity.AddItem(lastOperation.EmployeeIssueOperation, barcode));
			else if(lastOperation?.CurrentEmployee != null && lastOperation.OverNormOperation != null)
				AddOrExtendItem(barcode,
					i => i.ReturnFrom == ReturnFrom.OverNorm && DomainHelper.EqualDomainObjects(i.IssuedOverNormOperation, lastOperation.OverNormOperation),
					() => Entity.AddItem(lastOperation.OverNormOperation, barcode));
			else if(lastOperation?.CurrentDutyNorm != null)
				AddOrExtendItem(barcode,
					i => i.ReturnFrom == ReturnFrom.DutyNorm && DomainHelper.EqualDomainObjects(i.IssuedDutyNormOnOperation, lastOperation.DutyNormIssueOperation),
					() => Entity.AddItem(lastOperation.DutyNormIssueOperation, barcode));
			else {
				interactiveService.ShowMessage(ImportanceLevel.Warning, $"{barcode.Title}: ни к чему не привязан.");
				return;
			}
			CalculateTotal();
		}

		private void AddOrExtendItem(Barcode barcode, Func<ReturnItem, bool> isSameSourceOperation, Action addNewItem) {
			var existingItem = Entity.Items.FirstOrDefault(isSameSourceOperation);
			if(existingItem == null) {
				addNewItem();
				return;
			}
			if(!existingItem.CanEditAmount) {
				existingItem.AddBarcode(barcode);
				return;
			}
			interactiveService.ShowMessage(ImportanceLevel.Warning,
				$"{barcode.Title}: по этой выдаче в документе уже есть выдача без штрихкода, добавить со штрихкодом нельзя. ");
		}

		#endregion

		#region Заявки на обслуживание

		private IList<ServiceClaim> LoadClaims(IEnumerable<int> claimIds) {
			Barcode barcodeAlias = null;
			return UoW.Session.QueryOver<ServiceClaim>()
				.Where(x => x.Id.IsIn(claimIds.ToList()))
				.JoinAlias(x=>x.Barcode,  () => barcodeAlias)
				.Fetch(SelectMode.Fetch, x => x.Employee)
				.Fetch(SelectMode.Fetch, () => barcodeAlias.Nomenclature)
				.Fetch(SelectMode.Fetch, () => barcodeAlias.Size)
				.Fetch(SelectMode.Fetch,() => barcodeAlias.Height)
				.List();
		}

		//Этот документ не предназначен для закрытия заявок на обслуживание - это лишь дополнительная опция
		private bool ConfirmCloseClaim(ServiceClaim claim) {
			if(claim.IsClosed)
				return false;
			return interactiveService.Question($"Спецодежда прикреплена к заявке на обслуживание №{claim.Id}. Закрыть заявку?");
		}

		private void AddClaims(IList<ServiceClaim> claims) {
			var overNormOperations = overNormOperationRepository.GetActualIssuedOperations(claims, UoW);
			var employeeOperations = employeeIssueRepository.GetActualIssuedOperations(claims, UoW);
			var dutyNormOperations = dutyNormRepository.GetActualIssuedOperations(claims, UoW);

			var notAddedClaims = new List<int>();
			foreach(var claim in claims) {
				if(Entity.FindItemByBarcode(claim.Barcode) != null) {
					interactiveService.ShowMessage(ImportanceLevel.Info, $"{claim.Barcode.Title}: метка уже добавлена в этот документ.");
					continue;
				}
				if(overNormOperations.TryGetValue(claim.Id, out var overNormOperation)) {
					Entity.AddItem(overNormOperation, claim.Barcode, ConfirmCloseClaim(claim) ? claim : null);
					continue;
				}
				if(employeeOperations.TryGetValue(claim.Id, out var employeeOperation)) {
					Entity.AddItem(employeeOperation, claim.Barcode, ConfirmCloseClaim(claim) ? claim : null);
					continue;
				}
				if(dutyNormOperations.TryGetValue(claim.Id, out var dutyNormOperation)) {
					Entity.AddItem(dutyNormOperation, claim.Barcode, ConfirmCloseClaim(claim) ? claim : null);
					continue;
				}

				var claimWarehouse = claim.Barcode.LastOperation?.WarehouseOperation?.ReceiptWarehouse;
				if(claimWarehouse != null) {
					//Штрихкод сейчас числится на складе, а не выдан сотруднику/дежурной норме/вне нормы скорее всего просто стирка
					if(DomainHelper.EqualDomainObjects(claimWarehouse, Entity.Warehouse))
						interactiveService.ShowMessage(ImportanceLevel.Info,
							$"{claim.Barcode.Title}: уже числится на складе «{Entity.Warehouse.Name}», возврат не требуется.");
					else
						interactiveService.ShowMessage(ImportanceLevel.Warning,
							$"{claim.Barcode.Title}: числится на складе «{claimWarehouse.Name}». " +
							"Для перемещения на другой склад используйте документ перемещения.");

					//Заявку в отдельном UoW отрабатываем, чтобы она закрываласт независимо от сохранения документа.
					//По факту, здесь можно отработать мешок принесённый на склад в одно действие,
					//даже для стирок принятых со склада и по факту не требующих отдельного документа.
					if(ConfirmCloseClaim(claim)) {
						using(var claimUow = UnitOfWorkFactory.CreateWithoutRoot("Закрытие заявки на обслуживание")) {
							var claimToClose = claimUow.GetById<ServiceClaim>(claim.Id);
							claimToClose.ChangeState(ClaimState.Returned, user: userService.GetCurrentUser());
							claimToClose.IsClosed = true;
							var returnedComment = $"Возвращена на {claimWarehouse.Name}.";
							claimToClose.Comment = string.IsNullOrWhiteSpace(claimToClose.Comment)
								? returnedComment
								: $"{claimToClose.Comment} {returnedComment}";
							claimUow.Save(claimToClose);
							claimUow.Commit();
						}
					}
					continue;
				}
				notAddedClaims.Add(claim.Id);
			}
			if(notAddedClaims.Any())
				interactiveService.ShowMessage(
					ImportanceLevel.Warning,
					$"Заявки №{String.Join(", ", notAddedClaims)} не добавлены. Для их штрихкодов не найдена действующая выдача.");
			CalculateTotal();
		}

		#endregion

		#region Добавление из выдач

		/// <param name="returningOperation">Dictionary(operationId,amount)</param>
		public void AddFromDictionary(Dictionary<int, int> returningOperation) {
			var operations = UoW.Session.QueryOver<EmployeeIssueOperation>()
				.Where(x => x.Id.IsIn(returningOperation.Select(i => i.Key).ToList()))
				.Fetch(SelectMode.Fetch, x => x.NormItem)
				.Fetch(SelectMode.Fetch, x => x.IssuedOperation)
				.Fetch(SelectMode.Fetch, x => x.Employee)
				.Fetch(SelectMode.Fetch, x => x.Nomenclature)
				.Fetch(SelectMode.Fetch, x => x.WearSize)
				.Fetch(SelectMode.Fetch, x => x.Height)
				.List(); 
			foreach(var operation in operations) {
				AddEmployeeOperation(operation, returningOperation[operation.Id]);
			}
			CalculateTotal();
		}
		public void AddFromDictionaryDutyNorm(Dictionary<int, int> returningOperation) {
			var operations = UoW.Session.QueryOver<DutyNormIssueOperation>()
				.Where(x => x.Id.IsIn(returningOperation.Select(i => i.Key).ToList()))
				.Fetch(SelectMode.Fetch, x => x.DutyNormItem)
				.Fetch(SelectMode.Fetch, x => x.IssuedOperation)
				.Fetch(SelectMode.Fetch, x => x.DutyNorm)
				.Fetch(SelectMode.Fetch, x => x.Nomenclature)
				.Fetch(SelectMode.Fetch, x => x.WearSize)
				.Fetch(SelectMode.Fetch, x => x.Height)
				.List(); 
			foreach(var operation in operations) {
				AddDutyNormOperation(operation, returningOperation[operation.Id]);
			}
			CalculateTotal();
		}

		public void AddFromOverNormDictionary(Dictionary<int, int> returningOperation) {
			var operations = overNormOperationRepository.GetIssuedOperations(returningOperation.Keys, UoW);
			foreach(var operation in operations) {
				AddOverNormOperation(operation, returningOperation[operation.Id]);
			}
			CalculateTotal();
		}

		private void AddFromOverNormNodes(IList<OverNormIssuedJournalNode> nodes) {
			foreach(var node in nodes) {
				var operation = overNormOperationRepository.GetIssuedOperation(node.Id, UoW);
				AddOverNormOperation(operation, node.Amount);
			}
			CalculateTotal();
		}

		private void AddEmployeeOperation(EmployeeIssueOperation operation, int amount) {
			if(amount <= 0) {
				Entity.AddItem(operation, amount);
				return;
			}
			AddIssuedItems(operation, $"{operation.Employee?.ShortName}, {operation.Nomenclature?.Name ?? operation.ProtectionTools?.Name}", amount,
				barcodeOperationRepository.GetAvailableBarcodeIdsForReturn(operation, UoW),
				count => Entity.AddItem(operation, count), barcode => Entity.AddItem(operation, barcode));
		}

		private void AddDutyNormOperation(DutyNormIssueOperation operation, int amount) {
			if(amount <= 0) {
				Entity.AddItem(operation, amount);
				return;
			}
			AddIssuedItems(operation, $"{operation.DutyNorm?.Name}, {operation.Nomenclature?.Name ?? operation.ProtectionTools?.Name}", amount,
				barcodeOperationRepository.GetAvailableBarcodeIdsForReturn(operation, UoW),
				count => Entity.AddItem(operation, count), barcode => Entity.AddItem(operation, barcode));
		}

		private void AddOverNormOperation(OverNormOperation operation, int amount) {
			if(amount <= 0) {
				Entity.AddItem(operation, amount);
				return;
			}
			AddIssuedItems(operation, $"{operation.Employee?.ShortName}, {operation.Nomenclature?.Name}", amount,
				barcodeOperationRepository.GetAvailableBarcodeIdsForReturn(operation, UoW),
				count => Entity.AddItem(operation, count), barcode => Entity.AddItem(operation, barcode));
		}

		private void AddIssuedItems(IDomainObject operation, string issueTitle, int amount, IList<int> availableBarcodeIds,
			Action<int> addUnmarked, Action<Barcode> addMarked) {
			if(availableBarcodeIds.Count == 0) {
				addUnmarked(amount);
				return;
			}

			var existingJournal = NavigationManager.FindPage(this).SlavePages.OfType<IPage<BarcodeJournalViewModel>>()
				.FirstOrDefault(page => DomainHelper.EqualDomainObjects(operation, page.Tag));
			if(existingJournal != null) {
				NavigationManager.SwitchOn(existingJournal);
				return;
			}

			var unmarkedAmount = amount - availableBarcodeIds.Count;
			if(unmarkedAmount > 0 && interactiveService.Question(
				$"{issueTitle}\nДобавить в возврат вещи без штрихкодов ({unmarkedAmount} ед.) отдельной строкой?"))
				addUnmarked(unmarkedAmount);

			var addedBarcodeIds = Items.SelectMany(item => item.Barcodes)
				.Where(barcode => barcode != null)
				.Select(barcode => barcode.Id);
			var selectableBarcodeIds = availableBarcodeIds.Except(addedBarcodeIds).ToArray();
			if(selectableBarcodeIds.Length == 0) {
				interactiveService.ShowMessage(ImportanceLevel.Info, "Все доступные метки этой выдачи уже добавлены в документ.");
				return;
			}
			if(selectableBarcodeIds.Length == 1) {
				var barcode = UoW.GetById<Barcode>(selectableBarcodeIds[0]);
				if(barcode != null)
					addMarked(barcode);
				return;
			}

			var barcodeJournal = NavigationManager.OpenViewModel<BarcodeJournalViewModel>(
				this, OpenPageOptions.AsSlaveIgnoreHash,
				configureViewModel: journal => {
					journal.SelectionMode = JournalSelectionMode.Multiple;
					journal.OnSelectResult += (sender, e) => {
						var barcodeIds = e.GetSelectedObjects<BarcodeJournalNode>().Select(node => node.Id);
						foreach(var barcode in barcodeOperationRepository.GetBarcodes(barcodeIds, UoW))
							addMarked(barcode);
						CalculateTotal();
					};
				},
				addingRegistrations: builder => builder.RegisterInstance<Action<BarcodeJournalFilterViewModel>>(filter => {
					filter.CanUseFilter = false;
					filter.AllowedBarcodeIds = selectableBarcodeIds;
				}));
			if(barcodeJournal != null)
				barcodeJournal.Tag = operation;
		}

		#endregion

		#region Строки документа и итоги

		public void FillMaxAmount(DateTime? date = null) {
			var itemsEmp = Entity.Items.Where(i=>i.ReturnFrom==ReturnFrom.Employee).ToList();
			if(itemsEmp.Any()) {
				// для всех списаний/возвратов с сотрудника
				var operations = itemsEmp
					.Select(i=>i.ReturnFromEmployeeOperation)
					.Select(o=>o.IssuedOperation)
					.ToArray();
				var writtenOff=issueModel.CalculateWrittenOff(operations, UoW, date);
				foreach(var item in itemsEmp) {
					var operation = item.ReturnFromEmployeeOperation.IssuedOperation;
					item.MaxAmount = operation.Issued - (writtenOff.ContainsKey(operation.Id) ? writtenOff[operation.Id] : 0);
				}
			}
			var itemsDutyNorm = Entity.Items.Where(i=>i.ReturnFrom==ReturnFrom.DutyNorm).ToList();
			if(itemsDutyNorm.Any()) {
				// для всех списаний/возвратов с дежурной нормы
				var operations = itemsDutyNorm
					.Select(i=>i.ReturnFromDutyNormOperation)
					.Select(o=>o.IssuedOperation)
					.ToArray();
				var writtenOff=dutyNormRepository.CalculateWrittenOff(operations, UoW, date);
				foreach(var item in itemsDutyNorm) {
					var operation = item.ReturnFromDutyNormOperation.IssuedOperation;
					item.MaxAmount = operation.Issued - (writtenOff.ContainsKey(operation.Id) ? writtenOff[operation.Id] : 0);
				}
			}
			var itemsOverNorm = Entity.Items.Where(i => i.ReturnFrom == ReturnFrom.OverNorm).ToList();
			if(itemsOverNorm.Any()) {
				var operations = itemsOverNorm
					.Select(i => i.IssuedOverNormOperation)
					.ToArray();
				var writtenOff = CalculateOverNormReturned(operations);
				foreach(var item in itemsOverNorm) {
					var operation = item.IssuedOverNormOperation;
					item.MaxAmount = operation.WarehouseOperation.Amount - (writtenOff.ContainsKey(operation.Id) ? writtenOff[operation.Id] : 0);
				}
			}
		}
		
		public void DeleteItem(ReturnItem item) {
			if(item.Id > 0) {
				if(UoW.HasChanges)
					if(!Save())//Сохраняем документ если есть добавленные строки или другие изменения. Иначе получим исключение.
						return;
				deleteService.DeleteEntity<ReturnItem>(item.Id, UoW, () => Entity.RemoveItem(item));
			}
			else
				Entity.RemoveItem(item);
			OnPropertyChanged(nameof(CanRemoveItem));
			OnPropertyChanged(nameof(CanSetNomenclature));
			CalculateTotal();
		}
		
		public void SetNomenclature(ReturnItem item) {
			var selectJournal = NavigationManager.OpenViewModel<NomenclatureJournalViewModel>(this, OpenPageOptions.AsSlave);
			selectJournal.ViewModel.Filter.ProtectionTools = item.IssuedEmployeeOnOperation?.ProtectionTools; 
			selectJournal.ViewModel.SelectionMode = JournalSelectionMode.Single;
			selectJournal.ViewModel.OnSelectResult += (s, je) =>  SetNomenclatureSelected(item,je.SelectedObjects.First().GetId());
		}

		private void SetNomenclatureSelected(ReturnItem item, int selectedId) {
			item.Nomenclature = UoW.GetById<Nomenclature>(selectedId);
		}
		
		private void CalculateTotal() {
			Total = $"Позиций в документе: {Entity.Items.Count}  " +
			        $"Количество единиц: {Entity.Items.Sum(x => x.Amount)}";
		}

		#endregion

		#region Сохранение

		public override bool Save() {
			logger.Info ("Запись документа...");

			FillMaxAmount(Entity.Date);
			Entity.UpdateOperations(UoW);
			if (Entity.Id == 0)
				Entity.CreationDate = DateTime.Now;
			
			if (Entity.Id != 0)
			{
				var oldReturnClaims = UoW.Session.QueryOver<ReturnItem>()
					.Where(x => x.Document.Id == Entity.Id)
					.List();

				var currentReturnClaims = Entity.Items.Select(x => x.Id);

				var removedReturnClaims = oldReturnClaims
					.Where(x => !currentReturnClaims.Contains(x.Id) && x.ServiceClaim != null)
					.ToList();

				if (removedReturnClaims.Any())
				{
					logger.Info("Обнаружены удалённые строки возврата со стирки, обновляем статус...");

					foreach (var removedReturnClaim in removedReturnClaims)
					{
						removedReturnClaim.ServiceClaim.IsClosed = false;
						removedReturnClaim.ServiceClaim.ChangeState(ClaimState.AwaitIssue);

					}
					UoW.Commit();
				}
			}
			
			if(!base.Save()) {
            	logger.Info("Не Ок.");
            	return false;
            }

			var employeeOperations = Entity.Items.Where(r => r.ReturnFrom == ReturnFrom.Employee)
				.Select(w => w.ReturnFromEmployeeOperation)
				.Where(w => w.ProtectionTools != null)
				.ToArray();
			if(employeeOperations.Any()) {
				logger.Info("Обновляем записи о выданной одежде в карточке сотрудника...");
				Entity.UpdateEmployeeWearItems(UoW);
				UoW.Commit();
			}
			
			logger.Info ("Ok");
			return true;
		}

		private Dictionary<int, int> CalculateOverNormReturned(OverNormOperation[] operations) {
			var currentReturnOperationIds = Entity.Items
				.Where(i => i.ReturnFrom == ReturnFrom.OverNorm)
				.Select(i => i.ReturnFromOverNormOperation?.Id ?? 0)
				.Where(id => id > 0)
				.ToArray();

			return overNormOperationRepository.GetReturnedAmounts(operations, currentReturnOperationIds, UoW);
		}

		#endregion

		#region Печать

		public void PrintReturnDoc(ReturnDocReportEnum doc) 
		{
			
			if (UoW.HasChanges && !interactiveService.Question("Перед печатью документ будет сохранён. Продолжить?"))
				return;
			if (!Save())
				return;
			
			var reportInfo = new ReportInfo {
				Title = doc == ReturnDocReportEnum.ReturnSheet ? $"Возврат №{Entity.DocNumber ?? Entity.Id.ToString()}"
					: $"Ведомость №{Entity.DocNumber ?? Entity.Id.ToString()}",
				Identifier = doc.GetAttribute<ReportIdentifierAttribute>().Identifier,
				Parameters = new Dictionary<string, object> {
					{ "id",  Entity.Id },
					{"printPromo", featuresService.Available(WorkwearFeature.PrintPromo)}
				}
			};
			NavigationManager.OpenViewModel<RdlViewerViewModel, ReportInfo>(this, reportInfo);
		}
		public enum ReturnDocReportEnum
		{
			[Display(Name = "Лист возврата")]
			[ReportIdentifier("Documents.ReturnSheet")]
			ReturnSheet,
			[Display(Name = "Ведомость возврата книжная")]
			[ReportIdentifier("Statements.ReturnStatementVertical")]
			ReturnStatementVertical,
			[Display(Name = "Ведомость возврата альбомная")]
			[ReportIdentifier("Statements.ReturnStatementHorizontal")]
			ReturnStatementHorizontal
		}
		
		#endregion
		
	}
}
