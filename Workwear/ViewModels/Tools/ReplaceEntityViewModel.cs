using System;
using System.Linq;
using Autofac;
using QS.Deletion;
using QS.Dialog;
using QS.DomainModel.Entity;
using QS.DomainModel.UoW;
using QS.Extensions.Observable.Collections.List;
using QS.Navigation;
using QS.Validation;
using QS.ViewModels.Control.EEVM;
using QS.ViewModels.Dialog;
using QS.ViewModels.Extension;
using Workwear.Domain.Company;
using Workwear.Domain.Regulations;
using Workwear.Models.Operations;
using workwear.Journal.ViewModels.Regulations;
using Workwear.Tools;

namespace Workwear.ViewModels.Tools
{
	public class ReplaceEntityViewModel : UowDialogViewModelBase, IDialogDocumentation
	{
		static NLog.Logger logger = NLog.LogManager.GetCurrentClassLogger();
		
		private readonly ReplaceEntity replaceEntity;
		private readonly EmployeeIssueModel employeeIssueModel;
		private readonly IInteractiveMessage interactive;
		private readonly IGuiDispatcher guiDispatcher;

		public ReplaceEntityViewModel(
			IUnitOfWorkFactory unitOfWorkFactory,
			INavigationManager navigation,
			ILifetimeScope autofacScope,
			ReplaceEntity replaceEntity,
			EmployeeIssueModel employeeIssueModel,
			IInteractiveMessage interactive,
			IGuiDispatcher guiDispatcher,
			IValidator validator = null) : base(unitOfWorkFactory, navigation, validator)
		{
			Title = "Замена ссылок на объекты";
			this.replaceEntity = replaceEntity ?? throw new ArgumentNullException(nameof(replaceEntity));
			this.employeeIssueModel = employeeIssueModel ?? throw new ArgumentNullException(nameof(employeeIssueModel));
			this.interactive = interactive ?? throw new ArgumentNullException(nameof(interactive));
			this.guiDispatcher = guiDispatcher ?? throw new ArgumentNullException(nameof(guiDispatcher));

			var entryBuilder = new CommonEEVMBuilderFactory(this, UoW, navigation) {
				AutofacScope = autofacScope
			};
			
			TargetEntryViewModel = entryBuilder.ForEntity<ProtectionTools>().MakeByType().Finish();
			TargetEntryViewModel.Changed += TargetEntryViewModel_Changed;
			SourceList.ContentChanged += (s, a) => OnPropertyChanged(nameof(SensitiveReplaceButton));
		}

		#region IDialogDocumentation
		public string DocumentationUrl => DocHelper.GetDocUrl("manipulation.html#replace-links");
		public string ButtonTooltip => DocHelper.GetDialogDocTooltip(Title);
		#endregion
		
		#region View Properties
		public IProgressBarDisplayable Progress {
			get => replaceEntity.Progress;
			set => replaceEntity.Progress = value;
		}
		
		public IProgressBarDisplayable ProgressTotal { get; set; }

		private bool removeSource;
		public virtual bool RemoveSource {
			get => removeSource;
			set => SetField(ref removeSource, value);
		}

		public IObservableList<ReplaceEntityItem> SourceList = new ObservableList<ReplaceEntityItem>();
		#endregion

		#region Entry
		public EntityEntryViewModel<ProtectionTools> TargetEntryViewModel;
		#endregion

		#region Sensetive
		public bool SensitiveReplaceButton => !InProgress && SourceList.Any() && TargetEntryViewModel.Entity != null 
		                                      && SourceList.Sum(x => x.TotalLinks) > 0
		                                      && SourceList.All(x => !TargetEntryViewModel.Entity.IsSame(x.Entity)) ;
		#endregion

		#region Internal
		private bool inProgress;
		[PropertyChangedAlso(nameof(SensitiveReplaceButton))]
		public virtual bool InProgress {
			get => inProgress;
			set => SetField(ref inProgress, value);
		}
		#endregion

		#region Events
		void TargetEntryViewModel_Changed(object sender, EventArgs e)
		{
			if(SourceList.Any(x => x.Entity.Id == TargetEntryViewModel.Entity?.Id)) {
				interactive.ShowMessage(ImportanceLevel.Error, "Выбранный целевой объект уже добавлен в список исходных объектов. Он не может быть добавлен в качестве целевого.");
				TargetEntryViewModel.CleanEntity();
			}
			OnPropertyChanged(nameof(SensitiveReplaceButton));
		}
		#endregion

		#region Действия View
		public void AddSourceItems()
		{
			var page = NavigationManager.OpenViewModel<ProtectionToolsJournalViewModel>(this, OpenPageOptions.AsSlave);
			page.ViewModel.SelectionMode = QS.Project.Journal.JournalSelectionMode.Multiple;
			page.ViewModel.OnSelectResult += Protection_OnSelectResult;
		}
		
		void Protection_OnSelectResult(object sender, QS.Project.Journal.JournalSelectedEventArgs e)
		{
			var ids = e.SelectedObjects.Select(x => x.GetId());
			var protections = UoW.GetById<ProtectionTools>(ids)
				.Where(p => 
					SourceList.All(x => x.Entity.Id != p.Id)
					&& p.Id != TargetEntryViewModel.Entity?.Id).ToList();
			
			guiDispatcher.RunInGuiTread(delegate {
				//Вызываем через очередь главного потока, чтобы успел закрыться журнал.
				//И пользователь видел прогресс в процессе поиска.
				InProgress = true;
				ProgressTotal.Start(protections.Count);
				foreach(var protection in protections) {
					ProgressTotal.Add(text: protection.Name);
					var item = new ReplaceEntityItem {
						Entity = protection,
						TotalLinks = replaceEntity.CalculateTotalLinks(UoW, protection)
					};
					SourceList.Add(item);
				}
				ProgressTotal.Close();
				InProgress = false;
			});
		}
		
		public void RemoveSourceItem(ReplaceEntityItem[] items)
		{
			foreach(var item in items)
				SourceList.Remove(item);
		}
		
		public void RunReplace()
		{
			InProgress = true;
			ProgressTotal.Start(SourceList.Count * 2 + (RemoveSource ? 2:1));
			int count = 0;
			foreach(var item in SourceList) {
				ProgressTotal.Add(text: item.Title);
				var sourceItems = UoW.Session.QueryOver<EmployeeCardItem>()
					.Where(x => x.ProtectionTools.Id == item.Entity.Id)
					.List();
				var employees = sourceItems.Select(x => x.EmployeeCard).Distinct().ToArray();
				// До замены запоминаем исходные строки, для которых уже есть целевая потребность.
				var duplicates = sourceItems.Where(source => source.EmployeeCard.WorkwearItems
					.Any(x => x.ProtectionTools.Id == TargetEntryViewModel.Entity.Id)).ToList();
				count += replaceEntity.ReplaceEverywhere(UoW, item.Entity, TargetEntryViewModel.Entity);
				foreach(var duplicate in duplicates) {
					// Удаляем исходную строку без изменения её уникального ключа.
					duplicate.ProtectionTools = item.Entity;
					duplicate.EmployeeCard.WorkwearItems.Remove(duplicate);
					UoW.Delete(duplicate);
				}
				count -= duplicates.Count;
				ProgressTotal.Add(text: "Пересчитываем потребности сотрудников");
				employeeIssueModel.UpdateWorkwearItems(employees, UoW);
				UoW.Commit();
			}
			
			if(RemoveSource) {
				ProgressTotal.Add(text: "Удаление исходных объектов");
				foreach(var item in SourceList) {
					UoW.Delete(item.Entity);
				}
				UoW.Commit();
			}
			ProgressTotal.Add();
			logger.Info("Заменено {0} ссылок.", count);
			SourceList.Clear();
			TargetEntryViewModel.CleanEntity();
			InProgress = false;
			ProgressTotal.Close();
		}
		#endregion
	}
	
	public class ReplaceEntityItem
	{
		public string Title => Entity.Name;
		public ProtectionTools Entity { get; set; }
		public int TotalLinks {get; set;}
	} 
}
