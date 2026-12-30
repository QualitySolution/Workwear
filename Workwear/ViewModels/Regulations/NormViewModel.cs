using System;
using System.Collections.Generic;
using System.Linq;
using Autofac;
using Grpc.Core;
using NHibernate;
using QS.Dialog;
using QS.Dialog.ViewModels;
using QS.DomainModel.Entity;
using QS.DomainModel.NotifyChange;
using QS.DomainModel.UoW;
using QS.Navigation;
using QS.Project.Domain;
using QS.Utilities.Debug;
using QS.Validation;
using QS.ViewModels.Dialog;
using QS.ViewModels.Extension;
using Workwear.Domain.Company;
using Workwear.Domain.Regulations;
using workwear.Journal.ViewModels.Regulations;
using Workwear.Models.Operations;
using Workwear.Models.Regulations;
using Workwear.Repository.Company;
using Workwear.Repository.Operations;
using Workwear.Tools;
using Workwear.Tools.Features;
using Workwear.Tools.Regulations;
using Workwear.Tools.Sizes;
using Workwear.ViewModels.Regulations.NormChildren;
using Workwear.ViewModels.Stock;
using QS.Cloud.WorkwearDictionary.Client;
//Алиасы на сервис ЕТН.
using EtnNorm = QS.Cloud.WorkwearDictionary.Norm;
using EtnApp = QS.Cloud.WorkwearDictionary.App;

namespace Workwear.ViewModels.Regulations
{
	public class NormViewModel : EntityDialogViewModelBase<Norm>, ISelectItem, IDialogDocumentation
	{
		private static NLog.Logger logger = NLog.LogManager.GetCurrentClassLogger();
		private readonly EmployeeIssueRepository employeeIssueRepository;
		private readonly IInteractiveService interactive;
		private readonly IEntityChangeWatcher changeWatcher;
		private readonly EmployeeRepository employeeRepository;
		private readonly BaseParameters baseParameters;
		private readonly EmployeeIssueModel issueModel;
		private readonly ModalProgressCreator progressCreator;
		private readonly EtnDictionaryService etnDictionaryService;
		private readonly IEtnComplectResolver etnComplectResolver;
		private readonly SizeService sizeService;

		public NormViewModel(
			IEntityUoWBuilder uowBuilder,
			IUnitOfWorkFactory unitOfWorkFactory,
			UnitOfWorkProvider unitOfWorkProvider,
			EmployeeIssueRepository employeeIssueRepository,
			INavigationManager navigation,
			IInteractiveService interactive,
			IEntityChangeWatcher changeWatcher,
			EmployeeRepository employeeRepository,
			BaseParameters baseParameters,
			EmployeeIssueModel issueModel,
			ModalProgressCreator progressCreator,
			FeaturesService featuresService,
			ILifetimeScope autofacScope,
			EtnDictionaryService etnDictionaryService = null,
			IEtnComplectResolver etnComplectResolver = null,
			SizeService sizeService = null,
			IValidator validator = null) : base(uowBuilder, unitOfWorkFactory, navigation, validator, unitOfWorkProvider)
		{
			this.employeeIssueRepository = employeeIssueRepository ?? throw new ArgumentNullException(nameof(employeeIssueRepository));
			this.interactive = interactive;
			this.changeWatcher = changeWatcher ?? throw new ArgumentNullException(nameof(changeWatcher));
			this.employeeRepository = employeeRepository;
			this.baseParameters = baseParameters ?? throw new ArgumentNullException(nameof(baseParameters));
			this.issueModel = issueModel ?? throw new ArgumentNullException(nameof(issueModel));
			this.progressCreator = progressCreator ?? throw new ArgumentNullException(nameof(progressCreator));
			this.etnDictionaryService = etnDictionaryService;
			this.etnComplectResolver = etnComplectResolver;
			this.sizeService = sizeService;

			var performance = new PerformanceHelper(logger: logger);
			var normConditionQuery = UoW.Session.QueryOver<NormCondition>()
				.Future();

			UoW.Session.QueryOver<NormItem>()
				.Where(x => x.Norm.Id == Entity.Id)
				.Fetch(SelectMode.Fetch, x => x.ProtectionTools)
				.Fetch(SelectMode.Fetch, x => x.ProtectionTools.Type)
				.Future();

			NormConditions = normConditionQuery.ToList();
			NormConditions.Insert(0, null);
			if(Entity.Id == 0)
				LastUpdate = "Новая норма";
			else {
				List<DateTime> lastUpdates = new List<DateTime>();
				lastUpdates.Add(Entity.LastUpdate);
				if(Entity.Items.Any())
					lastUpdates.Add(Entity.Items.Max(x => x.LastUpdate));
				LastUpdate = lastUpdates.Max().ToString("dd/M/yyyy");
			}
			performance.CheckPoint("Запрос основных данных");
			VisibleNormCondition = featuresService.Available(WorkwearFeature.ConditionNorm);
			VisibleEtnDictionary = featuresService.Available(WorkwearFeature.EtnDictionary);

			var thisViewModel = new TypedParameter(typeof(NormViewModel), this);
			PostsViewModel = autofacScope.Resolve<NormPostsViewModel>(thisViewModel);
			EmployeesViewModel = autofacScope.Resolve<NormEmployeesViewModel>(thisViewModel);
			performance.CheckPoint("Создание дочерних вию моделей");
			
			this.changeWatcher.BatchSubscribe(SubscriberItems).OnlyForUow(UoW)
				.IfEntity<NormItem>()
				.AndWhere(x => x.Norm.Id == Entity.Id)
				.AndChangeType(TypeOfChangeEvent.Update)
				.AndChangeType(TypeOfChangeEvent.Insert)
				.AndDiffAnyOfProperties(
					x => x.ProtectionTools, 
					x => x.Amount,
					x => x.NormCondition,
					x => x.NormPeriod,
					x => x.PeriodCount,
					x => x.IsDisabled);

			this.changeWatcher.BatchSubscribe(e => needUpdateEmployees = true)
				.IfEntity<Norm>()
				.AndWhere(x => x.Id == Entity.Id)
				.AndChangeType(TypeOfChangeEvent.Update)
				.AndDiffAnyOfProperties(x => x.Archival);
			
			performance.CheckPoint("Конец");
			performance.PrintAllPoints(logger);
		}

		#region IDialogDocumentation
		public string DocumentationUrl => DocHelper.GetDocUrl("regulations.html#norms");
		public string ButtonTooltip => DocHelper.GetEntityDocTooltip(Entity.GetType());
		#endregion
		
		/// <summary>
		/// Копирует существующую в базе норму по id
		/// </summary>
		public void CopyNormFrom(int normId)
		{
			var norm = UoW.GetById<Norm>(normId);
			Entity.CopyFromNorm(norm);
		}

		#region Импорт из справочника ЕТН
		private EtnNormImportModel etnImportModel;

		/// <summary>
		/// Общий на все три приложения ЕТН - чтобы авто-созданные при импорте записи справочников
		/// копились в одном месте независимо от того, из какого приложения (1/2/3) и в каком порядке
		/// пользователь заполнял норму, и откатывались/подтверждались все разом в Save().
		/// </summary>
		private EtnNormImportModel EtnImportModel =>
			etnImportModel ?? (etnImportModel = new EtnNormImportModel(UoW, Entity, interactive, etnComplectResolver, sizeService));

		public virtual bool FillFromEtnSensitive => Entity.Id == 0;

		/// <summary>
		/// Сервис ЕТН авторизует по серийному номеру. Проверяем доступ заранее, чтобы показать понятное сообщение,
		/// а не ошибку загрузки в открывшемся диалоге.
		/// </summary>
		private bool CheckEtnAccess()
		{
			try {
				etnDictionaryService.GetNormsList(1, 1);
				return true;
			}
			catch(RpcException e) when(e.StatusCode == StatusCode.Unauthenticated) {
				interactive.ShowMessage(ImportanceLevel.Warning,
					"Справочник ЕТН работает с доступом по серийному номеру программы. " +
					"Проверьте введённый серийный номер (меню «Справка» → «Ввести серийный номер...»). " +
					"Если, по вашему мнению, он корректен, обратитесь в техническую поддержку разработчика.\n\n" +
					$"Ответ сервера: {e.Status.Detail}",
					"Нет доступа к справочнику ЕТН");
				return false;
			}
		}

		public void SelectFromEtn()
		{
			if(!CheckEtnAccess())
				return;
			var page = NavigationManager.OpenViewModel<EtnNormJournalViewModel>(this, OpenPageOptions.AsSlave);
			page.ViewModel.SelectionMode = QS.Project.Journal.JournalSelectionMode.Single;
			page.ViewModel.OnSelectResult += EtnNormSelection_OnSelectResult;
		}

		private void EtnNormSelection_OnSelectResult(object sender, QS.Project.Journal.JournalSelectedEventArgs e)
		{
			var etnNode = e.GetSelectedObjects<EtnNorm>().FirstOrDefault();
			if(etnNode == null)
				return;

			var etnNorm = etnDictionaryService.GetNormItems(etnNode.NormId);
			EtnImportModel.FillFromEtn(etnNorm);
		}

		/// <summary>
		/// Приложение 2 (СИЗ по опасностям) - выбор пунктов и предпросмотр строк на отдельной вкладке.
		/// </summary>
		public void SelectFromEtnHazards() => OpenEtnImport(EtnApp.Hazards);

		/// <summary>
		/// Приложение 3 (дерматологические СИЗ).
		/// </summary>
		public void SelectFromEtnDermal() => OpenEtnImport(EtnApp.Dermal);

		private void OpenEtnImport(EtnApp app)
		{
			if(!CheckEtnAccess())
				return;
			var page = NavigationManager.OpenViewModel<EtnImportViewModel, EtnApp>(this, app,
				OpenPageOptions.AsSlaveIgnoreHash);
			page.ViewModel.Accepted += EtnImport_Accepted;
		}

		private void EtnImport_Accepted(object sender, EtnImportPlan plan) => EtnImportModel.ApplyPlan(plan);
		#endregion

		#region Дочерние ViewModels
		public NormEmployeesViewModel EmployeesViewModel { get; }
		public NormPostsViewModel PostsViewModel { get; }
		#endregion
		
		#region Sensetive

		private bool saveSensitive = true;
		public virtual bool SaveSensitive {
			get => saveSensitive;
			set => SetField(ref saveSensitive, value);
		}

		private bool cancelSensitive = true;
		public virtual bool CancelSensitive {
			get => cancelSensitive;
			set => SetField(ref cancelSensitive, value);
		}

		#endregion
		
		#region Visible
		public bool VisibleNormCondition { get; }
		public bool VisibleEtnDictionary { get; }
		#endregion

		#region Свойства
		public List<NormCondition> NormConditions { get; set; }
		
		private NormItem selectedItem;
		public virtual NormItem SelectedItem {
			get => selectedItem;
			set => SetField(ref selectedItem, value);
		}

		private int currentTab = 1;
		public virtual int CurrentTab {
			get => currentTab;
			set {
				SetField(ref currentTab, value);
				if(currentTab == 2)
					PostsViewModel.OnShow();
				if(currentTab == 3)
					EmployeesViewModel.OnShow();
			}
		}
		public virtual String LastUpdate { get; }
		
		#endregion

		#region Действия View
		
		#region Строки нормы
		public void AddItem()
		{
			var page = NavigationManager.OpenViewModel<ProtectionToolsJournalViewModel>(this, OpenPageOptions.AsSlave);
			page.ViewModel.SelectionMode = QS.Project.Journal.JournalSelectionMode.Multiple;
			page.ViewModel.OnSelectResult += Protection_OnSelectResult;
		}

		void Protection_OnSelectResult(object sender, QS.Project.Journal.JournalSelectedEventArgs e)
		{
			foreach(var protectionNode in e.SelectedObjects) {
				var protectionTools = UoW.GetById<ProtectionTools>(protectionNode.GetId());
				Entity.AddItem(protectionTools);
			}
		}

		public void RemoveItem(NormItem toRemove)
		{
			IList<EmployeeCard> worksEmployees = null;

			if(toRemove.Id > 0) {
				logger.Info("Поиск ссылок на удаляемую строку нормы...");
				worksEmployees = EmployeeRepository.GetEmployeesDependenceOnNormItem(UoW, toRemove);
				if(worksEmployees.Count > 0) {
					List<string> operations = new List<string>();
					foreach(var emp in worksEmployees) {
						bool canSwitch = emp.UsedNorms.SelectMany(x => x.Items)
							.Any(i => i.Id != toRemove.Id && i.ProtectionTools.Id == toRemove.ProtectionTools.Id);
						if(canSwitch)
							operations.Add(String.Format("* У сотрудника {0} требование спецодежды будет переключено на другую норму.", emp.ShortName));
						else
							operations.Add(String.Format("* У сотрудника {0} будет удалено требование выдачи спецодежды.", emp.ShortName));
					}

					var mes = "При удалении строки нормы будут выполнены следующие операции:\n";
					mes += String.Join("\n", operations.Take(10));
					if(operations.Count > 10)
						mes += String.Format("\n... и еще {0}", operations.Count - 10);
					mes += "\nОткрытые диалоги этих сотрудников будут закрыты.\nВы уверены что хотите выполнить удаление?";
					logger.Info("Ок");
					if(!interactive.Question(mes))
						return;
				}
			}
			Entity.RemoveItem(toRemove);

			if(worksEmployees != null) {
				SaveSensitive = CancelSensitive = false;
				var progressPage = NavigationManager.OpenViewModel<ProgressWindowViewModel>(this); 
				progressPage.ViewModel.Progress.Start(worksEmployees.Count, text: "Обработка сотрудников...");

				foreach(var emp in worksEmployees) {
					issueModel.UpdateWorkwearItems(new[] { emp }, UoW);
					UoW.Save(emp);
					progressPage.ViewModel.Progress.Add();
				}

				SaveSensitive = CancelSensitive = true;
				NavigationManager.ForceClosePage(progressPage, CloseSource.FromParentPage);
			}
		}

		public void ReplaceNomenclature(NormItem item)
		{
			var page = NavigationManager.OpenViewModel<ProtectionToolsJournalViewModel>(this, OpenPageOptions.AsSlave);
			page.Tag = item;
			page.ViewModel.SelectionMode = QS.Project.Journal.JournalSelectionMode.Single;
			page.ViewModel.OnSelectResult += ProtectionReplace_OnSelectResult;
		}

		void ProtectionReplace_OnSelectResult(object sender, QS.Project.Journal.JournalSelectedEventArgs e)
		{
			var page = NavigationManager.FindPage((DialogViewModelBase)sender);
			var item = (NormItem)page.Tag;
			var selectedProtectionTools = e.GetSelectedObjects<ProtectionToolsJournalNode>().FirstOrDefault();
			if(selectedProtectionTools == null)
				return;

			var newProtectionTools = UoW.GetById<ProtectionTools>(selectedProtectionTools.Id);
			if(newProtectionTools == null) {
				interactive.ShowMessage(ImportanceLevel.Warning, "Выбранная номенклатура нормы была удалена.");
				return;
			}
			item.ProtectionTools = newProtectionTools;

			if(item.Id > 0) {
				logger.Info("Поиск ссылок на заменяемую строку нормы...");
				IList<EmployeeCard> worksEmployees = EmployeeRepository.GetEmployeesDependenceOnNormItem(UoW, item);
				var operations = employeeIssueRepository.GetOperationsForNormItem(new []{item}, q => q.Fetch(SelectMode.Fetch, x => x.Employee));
				if(worksEmployees.Count > 0) {
					var names = worksEmployees.Union(operations.Select(x => x.Employee)).Distinct().Select(x => x.ShortName).ToList();
					var mes = "Замена номенклатуры нормы затронет потребности и прошлые выдачи следующих сотрудников:\n";
					mes += String.Join(", ", names.Take(50));
					if(names.Count > 50)
						mes += String.Format("\n... и еще {0}", names.Count - 50);
					mes += "\nОткрытые диалоги этих сотрудников будут закрыты. Норма будет сохранена.\nВы уверены что хотите выполнить замену?";
					logger.Info("Ок");
					if(!interactive.Question(mes) || !Validate()) //В этом месте проводим валидацию, так как дальше норма будет сохранена, не надо проводить замену если норму нельзя сохранить.
						return;
					SaveSensitive = CancelSensitive = false;
					
					var progressPage = NavigationManager.OpenViewModel<ProgressWindowViewModel>(this);
					progressPage.ViewModel.Progress.Update("Обработка произведенных выдач...");
					foreach(var operation in operations) {
						operation.ProtectionTools = newProtectionTools;
						UoW.Save(operation);
						progressPage.ViewModel.Progress.Add();
					}
					logger.Info($"Заменены номенклатуры нормы в {operations.Count} операциях");
					
					progressPage.ViewModel.Progress.Start(worksEmployees.Count + operations.Count + 1, text: "Обработка сотрудников...");
					foreach(var emp in worksEmployees) {
						var source = emp.WorkwearItems.FirstOrDefault(x => item.IsSame(x.ActiveNormItem));
						if(source != null && !emp.WorkwearItems.Any(x => newProtectionTools.IsSame(x.ProtectionTools))
						   && !emp.RemovedWorkwearItems.Any(x => newProtectionTools.IsSame(x.ProtectionTools))) {
							var stillRequired = emp.UsedNorms.Where(n => !n.Archival).SelectMany(n => n.Items)
								.Any(x => !x.IsDisabled && !x.ProtectionTools.Archival && source.ProtectionTools.IsSame(x.ProtectionTools)
									&& x.NormCondition?.MatchesForEmployee(emp) != false);
							if(!stillRequired)
								source.ProtectionTools = newProtectionTools;
						}
						issueModel.UpdateWorkwearItems(new[] { emp }, UoW);
						UoW.Save(emp);
						progressPage.ViewModel.Progress.Add();
					}
					logger.Info($"Заменены потребности у {worksEmployees.Count} сотрудников");
					
					progressPage.ViewModel.Progress.Update("Сохранение нормы...");
					UoW.Commit(); //Здесь комит нужен для того чтобы при пересчете графф строился уже по новой номенклатуре нормы.
					Save();
					progressPage.ViewModel.Progress.Add();
					SaveSensitive = CancelSensitive = true;
					NavigationManager.ForceClosePage(progressPage, CloseSource.FromParentPage);
				}
			}
		}
		#endregion

		#region Контекстное меню строки нормы
		/// <summary>
		/// Ручной перечет операций выдачи через контекстное меню строки нормы.
		/// </summary>
		public void ReSaveLastIssue(NormItem normItem) 
		{
			if(UoW.HasChanges && !Save())
				return;
				
			logger.Info("Пересчитываем последнии выдачи сотрудников");
			var operations = employeeIssueRepository.GetOperationsForNormItem(
				new []{normItem}, 
				q => q.Fetch(
					SelectMode.Fetch, 
					x => x.Employee),
				beginDate: Entity.DateFrom);

			if(!operations.Any()) {
				interactive.ShowMessage(ImportanceLevel.Warning, "Последние выдачи отсутствуют. Нечего пересчитывать.");
				logger.Info("Нечего пересчитывать.");
				return;
			}

			var operationsLasts = operations
				.GroupBy(x => x.Employee)
				.Select(o => 
					o.OrderByDescending(d => d.OperationTime).First())
				.ToList();
			
			var answer = interactive.Question(
				new[] { "Все выдачи", "Только последние" },
				(Entity.DateFrom.HasValue ? $"C {Entity.DateFrom:d} по " : "По ") +
					  $"строке нормы было выполнено {operations.Count} выдач из них последних {operationsLasts.Count}. " +
				$"В зависимости от настроек учета, данный пересчет может так же изменять сроки начала использования СИЗ. " +
					  $"Какие выдачи пересчитывать?");
			if(answer == null)
				return;
			
			var modifiableOperations = answer == "Только последние" ? operationsLasts : operations;
			progressCreator.Title = "Обновляем операции выдачи";
			issueModel.RecalculateDateOfIssue(modifiableOperations, baseParameters, interactive, progress: progressCreator);
			logger.Info($"{modifiableOperations.Count()} операций обновлено.");
		}
		
		public void OpenProtectionTools(NormItem normItem) 
		{
			NavigationManager.OpenViewModel<ProtectionToolsViewModel, IEntityUoWBuilder>(this, EntityUoWBuilder.ForOpen(normItem.ProtectionTools.Id));
		}

		public void DisableNormItem(NormItem normItem) {
			normItem.IsDisabled = true;
		}

		public void EnableNormItem(NormItem normItem) {
			normItem.IsDisabled = false;
		}
		#endregion
		#endregion
		#region Сохранение
		List<NormItem> needRecalculateIssue = new List<NormItem>();
		bool needUpdateEmployees;
		
		private void SubscriberItems(EntityChangeEvent[] changeevents) {
			needUpdateEmployees = true;
			needRecalculateIssue = changeevents.Where(x => x.EventType == TypeOfChangeEvent.Update)
				.Select(x => x.GetEntity<NormItem>()).ToList();
		}
		
		public override bool Save()
		{
			if(etnImportModel != null && !etnImportModel.ConfirmAutoCreatedEntities())
				return false;

			needUpdateEmployees = false;
			needRecalculateIssue.Clear();
			if(!base.Save())
				return false;

			etnImportModel?.ClearAutoCreated();
			OnPropertyChanged(nameof(FillFromEtnSensitive));

			//Проверяем если есть активные выдачи измененным строкам нормы, предлагаем пользователю их пересчитать.
			if(needRecalculateIssue.Any()) {
				var operations = employeeIssueRepository.GetOperationsForNormItem(
					needRecalculateIssue.ToArray(), 
					q => q.Fetch(
						SelectMode.Fetch, 
						x => x.Employee),
					beginDate: Entity.DateFrom
				);
				//Оставляем только последние
				var operationsLasts = operations
					.GroupBy(x => $"{x.Employee.Id}.{x.NormItem.Id}")
					.Select(o => o.OrderByDescending(d => d.OperationTime).First())
					.ToList();

				if(operations.Any()) {
					var answer = interactive.Question(
						new[] { "Все выдачи", "Только последние", "Не пересчитывать" },
						(Entity.DateFrom.HasValue ? $"C {Entity.DateFrom:d} по " : "По ") + 
						$"измененным строкам нормы было выполнено {operations.Count} выдач из них последних {operationsLasts.Count}. " + 
						"Пересчитать сроки носки у уже выданного в соответствии с изменениями?");
					if(answer == "Все выдачи" || answer == "Только последние"){
						var modifiableOperations = answer == "Только последние" ? operationsLasts : operations;
						progressCreator.Title = "Обновляем операции выдачи";
						issueModel.RecalculateDateOfIssue(modifiableOperations, baseParameters, interactive, progress: progressCreator);
					}
				}
			}

			var employees = employeeRepository.GetEmployeesUseNorm(new []{Entity}, UoW);
			
			if (employees.Any() && needUpdateEmployees) 
			{
				logger.Info("Пересчитываем сотрудников");
				var progressPage = NavigationManager.OpenViewModel<ProgressWindowViewModel>(null);
				var progress = progressPage.ViewModel.Progress;
				progress.Start(employees.Count, text: "Обновляем потребности сотрудников");
				foreach (var employee in employees) {
					progress.Add(text: $"Обработка {employee.ShortName}");
					issueModel.UpdateWorkwearItems(new[] { employee }, UoW);
					UoW.Save(employee);
				}
				progress.Add(text: "Завершаем...");
				UoW.Commit();
				NavigationManager.ForceClosePage(progressPage, CloseSource.FromParentPage);
				logger.Info("Ok");
			}
			
			return true;
		}
		#endregion

		public void SelectItem(int id) {
			SelectedItem = Entity.Items.FirstOrDefault(x => x.Id == id);
		}
	}
}
