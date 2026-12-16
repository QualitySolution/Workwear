using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using Autofac;
using NHibernate;
using NHibernate.Criterion;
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
using Workwear.Domain.Regulations;
using Workwear.Domain.Stock;
using Workwear.Domain.Stock.Documents;
using Workwear.Domain.Users;
using workwear.Journal.Filter.ViewModels.Company;
using Workwear.Journal.Filter.ViewModels.Regulations;
using workwear.Journal.Filter.ViewModels.Stock;
using Workwear.Journal.Filter.ViewModels.Stock;
using workwear.Journal.ViewModels.Company;
using workwear.Journal.ViewModels.Regulations;
using workwear.Journal.ViewModels.Stock;
using Workwear.Journal.ViewModels.Stock;
using Workwear.Models.Operations;
using Workwear.Repository.Company;
using Workwear.Repository.Operations;
using Workwear.Repository.Regulations;
using Workwear.Repository.Stock;
using Workwear.Tools;
using Workwear.Tools.Barcodes;
using Workwear.Tools.Features;
using Workwear.Tools.Sizes;
using Workwear.ViewModels.ClothingService;
using Workwear.ViewModels.Company;
using Workwear.ViewModels.Postomats;

namespace Workwear.ViewModels.Stock.Documents
{
    public class WriteOffViewModel : PermittingEntityDialogViewModelBase<Writeoff>, IDialogDocumentation
    {
	    private readonly EmployeeIssueModel employeeIssueModel;
	    private readonly StockBalanceModel stockBalanceModel;
	    private static readonly Logger logger = LogManager.GetCurrentClassLogger();
        public SizeService SizeService { get; }
        public EmployeeCard Employee { get;}
        public DutyNorm DutyNorm { get;}
        public Warehouse CurWarehouse { get; set; }
        public FeaturesService FeaturesService { get; }
        private OrganizationRepository organizationRepository;
        private IInteractiveService interactive;
        public IList<Owner> Owners { get; }
        public IList<CausesWriteOff> CausesWriteOffs { get; }
        private DutyNormRepository dutyNormRepository;
        private readonly BarcodeService barcodeService;
        private readonly BarcodeRepository barcodeRepository;
        private readonly BarcodeOperationRepository barcodeOperationRepository;

        #region Конструктор

        public WriteOffViewModel(
            IEntityUoWBuilder uowBuilder,
            IUnitOfWorkFactory unitOfWorkFactory,
            INavigationManager navigation,
            IInteractiveService interactive,
			ICurrentPermissionService permissionService,
            ILifetimeScope autofacScope,
            IUserService userService,
            BaseParameters baseParameters,
            UnitOfWorkProvider unitOfWorkProvider,
            SizeService sizeService,
            FeaturesService featuresService,
            EmployeeIssueModel issueModel,
            StockBalanceModel stockBalanceModel,
            OrganizationRepository organizationRepository,
            DutyNormRepository dutyNormRepository,
            BarcodeService barcodeService,
            BarcodeRepository barcodeRepository,
            BarcodeOperationRepository barcodeOperationRepository,
            EmployeeCard employee = null,
            DutyNorm dutyNorm = null,
            IValidator validator = null) : base(uowBuilder, unitOfWorkFactory, navigation, permissionService, interactive, validator, unitOfWorkProvider) {
	        this.employeeIssueModel = issueModel ?? throw new ArgumentNullException(nameof(issueModel));
	        this.stockBalanceModel = stockBalanceModel ?? throw new ArgumentNullException(nameof(stockBalanceModel));
	        FeaturesService = featuresService;
            SizeService = sizeService;
            NavigationManager = navigation;
            this.interactive = interactive;
            this.organizationRepository = organizationRepository ?? throw new ArgumentNullException(nameof(organizationRepository));
            this.dutyNormRepository=dutyNormRepository ?? throw new ArgumentNullException(nameof(dutyNormRepository));
            this.barcodeService = barcodeService ?? throw new ArgumentNullException(nameof(barcodeService));
            this.barcodeRepository = barcodeRepository ?? throw new ArgumentNullException(nameof(barcodeRepository));
            this.barcodeOperationRepository = barcodeOperationRepository ?? throw new ArgumentNullException(nameof(barcodeOperationRepository));
            SetDocumentDateProperty(e => e.Date);

            var ownersQuery = UoW.Session.QueryOver<Owner>().Future();
            var causesWriteOffQuery = UoW.Session.QueryOver<CausesWriteOff>().Future();

            if(Entity.Id > 0)
                PreloadDocument();
            
            Entity.Items.ContentChanged += (sender, args) =>  CalculateTotal();
            CalculateTotal();
            
            if (Entity.Id == 0) {
	            Entity.CreatedbyUser = userService.GetCurrentUser();
            }
            Employee = UoW.GetInSession(employee);
            DutyNorm = UoW.GetInSession(dutyNorm);
            Owners = ownersQuery.ToList();
            CausesWriteOffs = causesWriteOffQuery.ToList();
            var entryBuilder = new CommonEEVMBuilderFactory<Writeoff>(this, Entity, UoW, navigation) {
	            AutofacScope = autofacScope ?? throw new ArgumentNullException(nameof(autofacScope))
            };
            
            ResponsibleDirectorPersonEntryViewModel = entryBuilder.ForProperty(x => x.Director)
	            .UseViewModelJournalAndAutocompleter<LeadersJournalViewModel>()
	            .UseViewModelDialog<LeadersViewModel>()
	            .Finish();
            ResponsibleDirectorPersonEntryViewModel.IsEditable = CanEdit;
	            
            ResponsibleChairmanPersonEntryViewModel = entryBuilder.ForProperty(x => x.Chairman)
	            .UseViewModelJournalAndAutocompleter<LeadersJournalViewModel>()
	            .UseViewModelDialog<LeadersViewModel>()
	            .Finish();
            ResponsibleChairmanPersonEntryViewModel.IsEditable = CanEdit;
	            
            ResponsibleOrganizationEntryViewModel = entryBuilder.ForProperty(x => x.Organization)
	            .UseViewModelJournalAndAutocompleter<OrganizationJournalViewModel>()
	            .UseViewModelDialog<OrganizationViewModel>()
	            .Finish();
            ResponsibleOrganizationEntryViewModel.IsEditable = CanEdit;
	            
            if(Entity.Id == 0)
	            Entity.Organization = organizationRepository.GetDefaultOrganization(UoW, autofacScope.Resolve<IUserService>().CurrentUserId);

            if(Entity.Id == 0) {
	            Entity.CreatedbyUser = userService.GetCurrentUser();
	            logger.Info($"Создание Нового документа Списания");
            } else {
	            AutoDocNumber = String.IsNullOrWhiteSpace(Entity.DocNumber);
	            LoadWarehouseBarcodes();
            }

            Validations.Clear();
            Validations.Add(
	            new ValidationRequest(Entity, 
		            new ValidationContext(Entity, 
			            new Dictionary<object, object> { {nameof(BaseParameters), baseParameters} } 
		            )));
        }

        #endregion

        #region Загрузка документа

        private void PreloadDocument() {
            var documentQuery = UoW.Session.QueryOver<Writeoff>()
                .Where(x => x.Id == Entity.Id)
                .Fetch(SelectMode.ChildFetch, x => x)
                .Fetch(SelectMode.Fetch, x => x.CreatedbyUser)
                .Fetch(SelectMode.Fetch, x => x.Director)
                .Fetch(SelectMode.Fetch, x => x.Chairman)
                .Fetch(SelectMode.Fetch, x => x.Organization)
                .Future();

            WriteoffItem itemAlias = null;
            UoW.Session.QueryOver<Writeoff>()
                .Where(x => x.Id == Entity.Id)
                .Fetch(SelectMode.ChildFetch, x => x)
                .Left.JoinAlias(x => x.Items, () => itemAlias)
                .Fetch(SelectMode.Fetch, x => x.Items)
                .Fetch(SelectMode.Fetch, () => itemAlias.Nomenclature)
                .Fetch(SelectMode.Fetch, () => itemAlias.Nomenclature.Type)
                .Fetch(SelectMode.Fetch, () => itemAlias.WearSize)
                .Fetch(SelectMode.Fetch, () => itemAlias.Height)
                .Fetch(SelectMode.Fetch, () => itemAlias.Warehouse)
                .Fetch(SelectMode.Fetch, () => itemAlias.WarehouseOperation)
                .Fetch(SelectMode.Fetch, () => itemAlias.WarehouseOperation.Owner)
                .Fetch(SelectMode.Fetch, () => itemAlias.EmployeeWriteoffOperation)
                .Fetch(SelectMode.Fetch, () => itemAlias.EmployeeWriteoffOperation.Employee)
                .Fetch(SelectMode.Fetch, () => itemAlias.DutyNormWriteOffOperation)
                .Fetch(SelectMode.Fetch, () => itemAlias.DutyNormWriteOffOperation.DutyNorm)
                .Fetch(SelectMode.Fetch, () => itemAlias.CausesWriteOff)
                .Future();

            Leader memberAlias = null;
            UoW.Session.QueryOver<Writeoff>()
                .Where(x => x.Id == Entity.Id)
                .Fetch(SelectMode.ChildFetch, x => x)
                .Left.JoinAlias(x => x.Members, () => memberAlias)
                .Fetch(SelectMode.Fetch, x => x.Members)
                .Future();

            if(FeaturesService.Available(WorkwearFeature.Barcodes)) {
                PreloadEmployeeBarcodes();
                PreloadDutyNormBarcodes();
            }

            documentQuery.SingleOrDefault();
        }

        private void PreloadEmployeeBarcodes() {
            EmployeeIssueOperation operationAlias = null;
            WriteoffItem itemAlias = null;
            BarcodeOperation barcodeOperationAlias = null;

            UoW.Session.QueryOver(() => operationAlias)
                .JoinEntityAlias(
                    () => itemAlias,
                    () => itemAlias.EmployeeWriteoffOperation.Id == operationAlias.Id,
                    JoinType.InnerJoin)
                .Left.JoinAlias(() => operationAlias.BarcodeOperations, () => barcodeOperationAlias)
                .Fetch(SelectMode.Fetch, () => operationAlias.BarcodeOperations)
                .Fetch(SelectMode.Fetch, () => barcodeOperationAlias.Barcode)
                .Where(() => itemAlias.Document.Id == Entity.Id)
                .Future();
        }

        private void PreloadDutyNormBarcodes() {
            DutyNormIssueOperation operationAlias = null;
            WriteoffItem itemAlias = null;
            BarcodeOperation barcodeOperationAlias = null;

            UoW.Session.QueryOver(() => operationAlias)
                .JoinEntityAlias(
                    () => itemAlias,
                    () => itemAlias.DutyNormWriteOffOperation.Id == operationAlias.Id,
                    JoinType.InnerJoin)
                .Left.JoinAlias(() => operationAlias.BarcodeOperations, () => barcodeOperationAlias)
                .Fetch(SelectMode.Fetch, () => operationAlias.BarcodeOperations)
                .Fetch(SelectMode.Fetch, () => barcodeOperationAlias.Barcode)
                .Where(() => itemAlias.Document.Id == Entity.Id)
                .Future();
        }
        
        private void LoadWarehouseBarcodes() {
	        var warehouseItems = Entity.Items.Where(i => i.WriteoffFrom == WriteoffFrom.Warehouse && i.WarehouseOperation?.Id > 0).ToList();
	        if(!warehouseItems.Any())
		        return;

	        var warehouseOperationIds = warehouseItems.Select(i => i.WarehouseOperation.Id).ToArray();
	        var barcodeOperations = UoW.Session.QueryOver<BarcodeOperation>()
		        .WhereRestrictionOn(x => x.WarehouseOperation.Id).IsIn(warehouseOperationIds)
		        .Fetch(SelectMode.Fetch, x => x.Barcode)
		        .List();

	        foreach(var item in warehouseItems)
		        item.WarehouseBarcodeOperations = barcodeOperations.Where(bo => bo.WarehouseOperation.Id == item.WarehouseOperation.Id).ToList();
        }

        #endregion

        #region IDialogDocumentation
        public string DocumentationUrl => DocHelper.GetDocUrl("stock-documents.html#writeoff");
        public string ButtonTooltip => DocHelper.GetEntityDocTooltip(Entity.GetType());
        #endregion
        
        #region Свойства для View
        
        public EntityEntryViewModel<Leader> ResponsibleDirectorPersonEntryViewModel { get; set; }
        public EntityEntryViewModel<Leader> ResponsibleChairmanPersonEntryViewModel { get; set; }
        public EntityEntryViewModel<Organization> ResponsibleOrganizationEntryViewModel { get; set; }
        
        public bool CanChangeDocDate => CanEdit && PermissionService.ValidatePresetPermission("can_change_document_date");
        public bool SensitiveDocNumber => CanEdit && !AutoDocNumber;
        public bool BarcodesVisible => FeaturesService.Available(WorkwearFeature.Barcodes);
        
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
        
        private string total;
        public string Total {
            get => total;
            set => SetField(ref total, value);
        }
        #endregion

        #region Добавление со склада
        public void AddFromStock() {
            NavigationManager.OpenViewModel<StockBalanceJournalViewModel>(this, OpenPageOptions.AsSlave,
                    configureViewModel: journal => {
                        journal.SelectionMode = JournalSelectionMode.Multiple;
                        journal.OnSelectResult += SelectFromStock_OnSelectResult;
                    },
	                addingRegistrations: builder => {
		                builder.RegisterInstance<Action<StockBalanceFilterViewModel>>(
			                filter => {
				                if(CurWarehouse != null) {
					                filter.Warehouse = CurWarehouse;
					                filter.CanChooseAmount = true;
				                }
			                });
	                });
        }
        private void SelectFromStock_OnSelectResult(object sender, JournalSelectedEventArgs e) {
	        var selectVM = sender as StockBalanceJournalViewModel;
	        var addedAmount = selectVM.Filter.AddAmount;
	        var warehouse = selectVM.Filter.Warehouse;
	        var date = selectVM.Filter.Date;
	        foreach (var node in e.GetSelectedObjects<StockBalanceJournalNode>()) {
		        var count = addedAmount == AddedAmount.One ? 1 : (addedAmount == AddedAmount.Zero ? 0 : node.Amount);
		        AddFromStockPosition(node.GetStockPosition(UoW), warehouse, date, node.Amount, count);
	        }
	        CalculateTotal();
        }

        /// <summary>
        /// Добавляет складскую позицию в списание и предлагает выбрать метки, если доступно несколько вариантов.
        /// </summary>
        private void AddFromStockPosition(StockPosition stockPosition, Warehouse warehouse, DateTime date, int balance, int count) {
	        if(count <= 0) {
		        Entity.AddItem(stockPosition, warehouse, count);
		        return;
	        }

	        if(SwitchToBarcodeSelector(tag => tag is StockBarcodeAddContext existing
		        && date.Date == existing.Date && DomainHelper.EqualDomainObjects(warehouse, existing.Warehouse)
		        && stockPosition.Equals(existing.StockPosition)))
		        return;

	        var barcodeIds = barcodeService.GetBarcodeIdsOnWarehouse(UoW, stockPosition, warehouse, date);
	        if(barcodeIds.Count == 0) {
		        Entity.AddItem(stockPosition, warehouse, count);
		        return;
	        }

	        var unmarked = ConfirmUnmarkedAmount(stockPosition.Nomenclature.Name, balance, barcodeIds.Count, count);
	        if(unmarked > 0)
		        Entity.AddItem(stockPosition, warehouse, unmarked);
	        if(unmarked == count)
		        return;

	        var remainingIds = GetSelectableBarcodeIds(barcodeIds);
	        if(remainingIds.Length == 0) {
		        //пока чтобы не наворачивать логику фильтрации в исходном журнале числящегося
		        interactive.ShowMessage(ImportanceLevel.Info, "Все доступные метки этой складской позиции уже добавлены в документ.");
		        return;
	        }
	        AddOrSelectBarcodes(new StockBarcodeAddContext(stockPosition, warehouse, date.Date), count - unmarked, remainingIds,
		        barcode => Entity.AddItem(stockPosition, warehouse, barcode));
        }

        private class StockBarcodeAddContext {
	        public StockBarcodeAddContext(StockPosition stockPosition, Warehouse warehouse, DateTime date) {
		        StockPosition = stockPosition;
		        Warehouse = warehouse;
		        Date = date;
	        }
	        public StockPosition StockPosition { get; }
	        public Warehouse Warehouse { get; }
	        public DateTime Date { get; }
        }

        #endregion

        #region Добавление из выдач

        public void AddFromEmployee() {
            NavigationManager.OpenViewModel<EmployeeBalanceJournalViewModel, EmployeeCard>(
                    this,
                    Employee,
                    OpenPageOptions.AsSlave,
                    configureViewModel: journal => journal.OnSelectResult += SelectFromEmployee_Selected,
                    addingRegistrations: builder => { builder.RegisterInstance<Action<EmployeeBalanceFilterViewModel>>(
	                    filter => {
		                    filter.DateSensitive = false;
		                    filter.CheckShowWriteoffVisible = false;
		                    filter.SubdivisionSensitive = Employee == null;
		                    filter.EmployeeSensitive = Employee == null;
		                    filter.Date = Entity.Date;
		                    filter.CanChooseAmount = true;
	                    });
                    });
        }
        private void SelectFromEmployee_Selected(object sender, JournalSelectedEventArgs e)
        {
            var operations = UoW.GetById<EmployeeIssueOperation>(e.GetSelectedObjects<EmployeeBalanceJournalNode>().Select(x => x.Id));
            var addedAmount = ((EmployeeBalanceJournalViewModel)sender).Filter.AddAmount;
            var balance = e.GetSelectedObjects<EmployeeBalanceJournalNode>().ToDictionary(k => k.Id, v => v.Balance);

            foreach (var operation in operations)
	            AddEmployeeOperation(operation, balance[operation.Id], addedAmount == AddedAmount.One ? 1 : (addedAmount == AddedAmount.Zero ? 0 : balance[operation.Id]));

            CalculateTotal();
        }

        /// <param name="writtenOffOperation">Dictionary(operationId,amount)</param>
        public void AddFromDictionary(Dictionary<int, int> writtenOffOperation) {
	        var operations = UoW.Session.QueryOver<EmployeeIssueOperation>()
		        .Where(x => x.Id.IsIn(writtenOffOperation.Select(i => i.Key).ToList()))
		        .Fetch(SelectMode.Fetch, x => x.NormItem)
		        .Fetch(SelectMode.Fetch, x => x.IssuedOperation)
		        .Fetch(SelectMode.Fetch, x => x.Employee)
		        .Fetch(SelectMode.Fetch, x => x.Nomenclature)
		        .Fetch(SelectMode.Fetch, x => x.WearSize)
		        .Fetch(SelectMode.Fetch, x => x.Height)
		        .List();
	        foreach(var operation in operations)
		        AddEmployeeOperation(operation, writtenOffOperation[operation.Id], writtenOffOperation[operation.Id]);
	        CalculateTotal();
        }

        private void AddEmployeeOperation(EmployeeIssueOperation operation, int balance, int amount) {
	        var barcodeIds = amount > 0 ? barcodeOperationRepository.GetAvailableBarcodeIdsForReturn(operation, UoW) : Array.Empty<int>();
	        AddIssuedItems(operation, $"{operation.Employee?.ShortName}, {operation.Nomenclature?.Name ?? operation.ProtectionTools?.Name}",
		        balance, amount, barcodeIds,
		        count => Entity.AddItem(operation, count), barcode => Entity.AddItem(operation, barcode));
        }

        public void AddFromDutyNorm() 
        {
	        var selectJournal = NavigationManager.OpenViewModel<DutyNormBalanceJournalViewModel>(
		        this,
		        OpenPageOptions.AsSlave,
		        configureViewModel: journal => journal.OnSelectResult += SelectFromDutyNorm_Selected,
		        addingRegistrations: builder => {
			        builder.RegisterInstance<Action<DutyNormBalanceFilterViewModel>>(
				        filter => {
					        filter.DateSensitive = false;
					        filter.DutyNorm = DutyNorm;
					        filter.DutyNormSensitive = DutyNorm == null;
					        filter.Date = Entity.Date;
				        });
		        });
        }

        private void SelectFromDutyNorm_Selected(object sender, JournalSelectedEventArgs e)
        {
	        var operations=UoW.GetById<DutyNormIssueOperation>(e.GetSelectedObjects<DutyNormBalanceJournalNode>().Select(x => x.Id));
	        var balance = e.GetSelectedObjects<DutyNormBalanceJournalNode>().ToDictionary(k => k.Id, v => v.Balance);
	        foreach(var operation in operations)
		        AddDutyNormOperation(operation, balance[operation.Id]);
	        CalculateTotal();
        }

        private void AddDutyNormOperation(DutyNormIssueOperation operation, int amount) {
	        var barcodeIds = amount > 0 ? barcodeOperationRepository.GetAvailableBarcodeIdsForReturn(operation, UoW) : Array.Empty<int>();
	        AddIssuedItems(operation, $"{operation.DutyNorm?.Name}, {operation.Nomenclature?.Name ?? operation.ProtectionTools?.Name}",
		        amount, amount, barcodeIds,
		        count => Entity.AddItem(operation, count), barcode => Entity.AddItem(operation, barcode));
        }

        private void AddIssuedItems(IDomainObject operation, string title, int balance, int count, IList<int> barcodeIds,
	        Action<int> addUnmarked, Action<Barcode> addMarked) {
	        if(barcodeIds.Count == 0) {
		        addUnmarked(count);
		        return;
	        }

	        if(SwitchToBarcodeSelector(tag => tag is IDomainObject issued && DomainHelper.EqualDomainObjects(operation, issued)))
		        return;

	        var unmarked = ConfirmUnmarkedAmount(title, balance, barcodeIds.Count, count);
	        if(unmarked > 0)
		        addUnmarked(unmarked);
	        if(unmarked == count)
		        return;

	        var remainingIds = GetSelectableBarcodeIds(barcodeIds);
	        if(remainingIds.Length == 0) {
		        interactive.ShowMessage(ImportanceLevel.Info, "Все доступные метки этой выдачи уже добавлены в документ.");
		        return;
	        }
	        AddOrSelectBarcodes(operation, count - unmarked, remainingIds, addMarked);
        }

        #endregion

        #region Подбор штрихкодов и немаркированный остаток

        private int ConfirmUnmarkedAmount(string title, int balance, int marked, int count) {
	        var unmarked = Math.Min(count, balance - marked);
	        return unmarked > 0 && interactive.Question(
		        $"{title}\nДобавить в списание вещи без штрихкодов ({unmarked} ед.) отдельной строкой?") ? unmarked : 0;
        }

        private bool SwitchToBarcodeSelector(Func<object, bool> isSameSource) {
	        var existing = NavigationManager.FindPage(this).SlavePages.OfType<IPage<BarcodeJournalViewModel>>()
		        .FirstOrDefault(page => isSameSource(page.Tag));
	        if(existing == null)
		        return false;

	        NavigationManager.SwitchOn(existing);
	        return true;
        }

        private int[] GetSelectableBarcodeIds(IEnumerable<int> barcodeIds) =>
	        barcodeIds.Except(Entity.Items.SelectMany(item => item.Barcodes)
		        .Where(barcode => barcode != null).Select(barcode => barcode.Id)).ToArray();

        private void AddOrSelectBarcodes(object context, int count, IList<int> barcodeIds,
	        Action<Barcode> addMarked) {
	        if(barcodeIds.Count == 1) {
		        var barcode = UoW.GetById<Barcode>(barcodeIds[0]);
		        if(barcode != null)
			        addMarked(barcode);
		        return;
	        }

	        var page = NavigationManager.OpenViewModel<BarcodeJournalViewModel>(
		        this, OpenPageOptions.AsSlaveIgnoreHash,
		        configureViewModel: journal => {
			        journal.SelectionMode = count == 1 ? JournalSelectionMode.Single : JournalSelectionMode.Multiple;
			        journal.TableSelectionMode = journal.SelectionMode;
			        journal.OnSelectResult += (sender, e) => {
				        var selectedIds = e.GetSelectedObjects<BarcodeJournalNode>().Select(node => node.Id);
				        var barcodes = barcodeOperationRepository.GetBarcodes(GetSelectableBarcodeIds(selectedIds), UoW);
				        if(barcodes.Count > count) {
					        interactive.ShowMessage(ImportanceLevel.Warning, $"Для этой позиции можно списать не более {count} штрихкодов.");
					        return;
				        }
				        foreach(var barcode in barcodes)
					        addMarked(barcode);
				        CalculateTotal();
			        };
		        },
		        addingRegistrations: builder => builder.RegisterInstance<Action<BarcodeJournalFilterViewModel>>(filter => {
			        filter.CanUseFilter = false;
			        filter.AllowedBarcodeIds = barcodeIds;
		        }));
	        if(page != null)
		        page.Tag = context;
        }

        #endregion

        #region Сканирование штрихкода

        public void AddFromScan() {
	        //Здесь зануления других моделей обязательно чтобы их не создавал DI
	        NavigationManager.OpenViewModelTypedArgs<ClothingAddViewModel>(
		        this,
		        new[] { typeof(PostomatDocumentViewModel), typeof(OverNormViewModel), typeof(ReturnViewModel), typeof(WriteOffViewModel), typeof(WarehouseTransferViewModel) },
		        new object[] { null, null, null, this, null });
        }

        public string ValidateBarcodeForScan(Barcode barcode) {
	        if(barcode == null)
		        return null;
	        barcode = UoW.GetById<Barcode>(barcode.Id);
	        if(Entity.FindItemByBarcode(barcode) != null)
		        return $"{barcode.Title}: метка уже добавлена в этот документ.";
	        var lastOperation = barcodeRepository.GetLastOperationAt(barcode, Entity.Date);
	        if((lastOperation?.EmployeeIssueOperation?.Issued ?? 0) <= 0
	           && (lastOperation?.DutyNormIssueOperation?.Issued ?? 0) <= 0
	           && lastOperation?.CurrentWarehouse == null)
		        return $"{barcode.Title} на {Entity.Date:d} не числится ни за сотрудником, ни за дежурной нормой, ни на складе.";
	        return null;
        }

        public void AddBarcode(Barcode barcode) {
	        barcode = UoW.GetById<Barcode>(barcode.Id);
	        var lastOperation = barcodeRepository.GetLastOperationAt(barcode, Entity.Date);

	        if((lastOperation?.EmployeeIssueOperation?.Issued ?? 0) > 0)
		        AddOrExtendEmployeeItem(barcode, lastOperation.EmployeeIssueOperation);
	        else if((lastOperation?.DutyNormIssueOperation?.Issued ?? 0) > 0)
		        AddOrExtendDutyNormItem(barcode, lastOperation.DutyNormIssueOperation);
	        else if(lastOperation?.CurrentWarehouse != null)
		        AddOrExtendWarehouseItem(barcode, lastOperation);
	        else {
		        interactive.ShowMessage(ImportanceLevel.Warning, $"{barcode.Title}: ни к чему не привязан.");
		        return;
	        }
	        CalculateTotal();
        }

        private void AddOrExtendEmployeeItem(Barcode barcode, EmployeeIssueOperation issuedOperation) {
	        var existing = Entity.Items.FirstOrDefault(i => i.WriteoffFrom == WriteoffFrom.Employee
		        && DomainHelper.EqualDomainObjects(i.EmployeeWriteoffOperation?.IssuedOperation, issuedOperation));
	        if(existing == null) {
		        Entity.AddItem(issuedOperation, barcode);
		        return;
	        }
	        if(!existing.CanEditAmount) {
		        existing.AddBarcode(barcode);
		        return;
	        }
	        interactive.ShowMessage(ImportanceLevel.Warning,
		        $"{barcode.Title}: по этой выдаче в документе уже есть списание без штрихкода, добавить со штрихкодом нельзя.");
        }

        private void AddOrExtendDutyNormItem(Barcode barcode, DutyNormIssueOperation issuedOperation) {
	        var existing = Entity.Items.FirstOrDefault(i => i.WriteoffFrom == WriteoffFrom.DutyNorm
		        && DomainHelper.EqualDomainObjects(i.DutyNormWriteOffOperation?.IssuedOperation, issuedOperation));
	        if(existing == null) {
		        Entity.AddItem(issuedOperation, barcode);
		        return;
	        }
	        if(!existing.CanEditAmount) {
		        existing.AddBarcode(barcode);
		        return;
	        }
	        interactive.ShowMessage(ImportanceLevel.Warning,
		        $"{barcode.Title}: по этой выдаче в документе уже есть списание без штрихкода, добавить со штрихкодом нельзя.");
        }

        private void AddOrExtendWarehouseItem(Barcode barcode, BarcodeOperation lastOperation) {
	        var warehouse = lastOperation.CurrentWarehouse;
	        var stockPosition = new StockPosition(
		        barcode.Nomenclature,
		        lastOperation.WarehouseOperation.WearPercent,
		        barcode.Size,
		        barcode.Height,
		        lastOperation.WarehouseOperation.Owner);
	        var existing = Entity.Items.FirstOrDefault(i => i.WriteoffFrom == WriteoffFrom.Warehouse
		        && i.WarehouseOperation?.ExpenseWarehouse == warehouse && stockPosition.Equals(i.StockPosition));
	        if(existing == null) {
		        Entity.AddItem(stockPosition, warehouse, barcode);
		        return;
	        }
	        if(!existing.CanEditAmount) {
		        existing.AddBarcode(barcode);
		        return;
	        }
	        interactive.ShowMessage(ImportanceLevel.Warning,
		        $"{barcode.Title}: по этой позиции в документе уже есть списание без штрихкода, добавить со штрихкодом нельзя.");
        }

        #endregion

        #region Строки документа

        public void FillMaxAmount(DateTime? date = null) {
	        var itemsWh = Entity.Items.Where(i => i.WriteoffFrom == WriteoffFrom.Warehouse).ToList();
	        if(itemsWh.Any()) {
		        // для всех списаний со склада
		        var nomenclatures = itemsWh.Select(i => i.Nomenclature);
		        stockBalanceModel.OnDate = date;
		        stockBalanceModel.ExcludeOperations = itemsWh.Select(i => i.WarehouseOperation);
		        stockBalanceModel.AddNomenclatures(nomenclatures);
		        foreach(var item in itemsWh)
			        item.MaxAmount = stockBalanceModel.GetAmount(item.StockPosition);
	        }
	        
	        var itemsEmp = Entity.Items.Where(i => i.WriteoffFrom == WriteoffFrom.Employee).ToList();
	        if(itemsEmp.Any()) {
		        // для всех списаний с сотрудника
		        var operations = itemsEmp
			        .Select(i => i.EmployeeWriteoffOperation)
			        .Select(o => o.IssuedOperation)
			        .ToArray();
		        var writtenOff = employeeIssueModel.CalculateWrittenOff(operations, UoW, date);

		        foreach(var item in itemsEmp) {
			        var operation = item.EmployeeWriteoffOperation.IssuedOperation;
					item.MaxAmount = operation.Issued -
						(writtenOff.ContainsKey(operation.Id) ? writtenOff[operation.Id] : 0);
		        }
	        }
	        var itemsDutyNorm = Entity.Items.Where(i=>i.WriteoffFrom==WriteoffFrom.DutyNorm).ToList();
	        if(itemsDutyNorm.Any()) {
		        // для всех списаний с дежурной нормы
		        var operations = itemsDutyNorm
			        .Select(i=>i.DutyNormWriteOffOperation)
			        .Select(o=>o.IssuedOperation)
			        .ToArray();
		        var writtenOff=dutyNormRepository.CalculateWrittenOff(operations, UoW, date);
		        foreach(var item in itemsDutyNorm) {
			        var operation = item.DutyNormWriteOffOperation.IssuedOperation;
			        item.MaxAmount = operation.Issued - (writtenOff.ContainsKey(operation.Id) ? writtenOff[operation.Id] : 0);
		        }
	        }
	        
        }
        public void DeleteItem(WriteoffItem item) {
            Entity.RemoveItem(item);
            CalculateTotal();
        }

        private void CalculateTotal() {
            Total = $"Позиций в документе: {Entity.Items.Count}  " +
                    $"Количество единиц: {Entity.Items.Sum(x => x.Amount)}";
        }

        #endregion

        #region Комиссия
        public void DeleteMember(Leader member) {
	        Entity.RemoveMember(member);
        }
        public void AddMembers() {
	        var selectPage = NavigationManager.OpenViewModel<LeadersJournalViewModel>(this, OpenPageOptions.AsSlave);
	        selectPage.ViewModel.SelectionMode = QS.Project.Journal.JournalSelectionMode.Multiple;
	        selectPage.ViewModel.OnSelectResult += MemberOnSelectResult;
        }
        void MemberOnSelectResult(object sender, JournalSelectedEventArgs e) {
	        var members = UoW.GetById<Leader>(e.SelectedObjects.Select(x => x.GetId()));
	        foreach(var member in members)
		        Entity.AddMember(member);
        }
        #endregion
        
        #region Сохранение
        public override bool Save() {
            logger.Info ("Запись документа...");
            
            FillMaxAmount(Entity.Date);
            Entity.UpdateOperations(UoW);
            if (Entity.Id == 0)
                Entity.CreationDate = DateTime.Now;
            
            if(AutoDocNumber)
	            Entity.DocNumber = null;

            if(!base.Save()) {
	            logger.Info("Не Ок.");
	            return false;
            }
            
            var employeeOperations = Entity.Items.Where(w => w.WriteoffFrom == WriteoffFrom.Employee)
	            .Select(w => w.EmployeeWriteoffOperation)
	            .Where(w => w.ProtectionTools != null)
	            .ToArray();
            if(employeeOperations.Any()) {
                logger.Info("Обновляем записи о выданной одежде в карточке сотрудника...");
                employeeIssueModel.UpdateNextIssue(employeeOperations, changeLog: (operation, s) => logger.Debug(s));
                UoW.Commit();
            }
            logger.Info ("Ok");
            return true;
        }
        
        #endregion

        #region Печать

        public void Print() {
	        if(UoW.HasChanges && !interactive.Question("Перед печатью документ будет сохранён. Продолжить?"))
		        return;
	        if (!Save())
		        return;
			
	        var reportInfo = new ReportInfo {
		        Title = String.Format("Акт списания №{0}", Entity.DocNumber ?? Entity.Id.ToString()),
		        Identifier = "Documents.WriteOffSheet",
		        Parameters = new Dictionary<string, object> {
			        { "id",  Entity.Id },
			        {"printPromo", FeaturesService.Available(WorkwearFeature.PrintPromo)},
		        }
	        };
	        NavigationManager.OpenViewModel<RdlViewerViewModel, ReportInfo>(this, reportInfo);
        }
        #endregion
    }
}
