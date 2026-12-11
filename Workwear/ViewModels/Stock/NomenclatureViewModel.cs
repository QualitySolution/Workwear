using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using Autofac;
using QS.Cloud.WearLk.Client;
using QS.Cloud.WearLk.Manage;
using QS.Dialog;
using QS.DomainModel.Entity;
using QS.DomainModel.UoW;
using QS.Navigation;
using QS.Project.Domain;
using QS.Utilities;
using QS.Validation;
using QS.ViewModels.Control.EEVM;
using QS.ViewModels.Dialog;
using QS.ViewModels.Extension;
using Workwear.Domain.Sizes;
using Workwear.Domain.Stock;
using Workwear.Journal.ViewModels.Catalog;
using Workwear.Models.Sizes;
using Workwear.Repository.Regulations;
using Workwear.Tools.Features;
using Workwear.Tools;
using Workwear.ViewModels.Communications;
using Workwear.ViewModels.Stock.NomenclatureChildren;
using workwear.Journal.ViewModels.Stock;

namespace Workwear.ViewModels.Stock
{
	public class NomenclatureViewModel : EntityDialogViewModelBase<Nomenclature>, IDialogDocumentation {
		private readonly FeaturesService featuresService;
		private readonly ProductsManagerService productsService;
		private readonly IInteractiveService interactive;
		private readonly ModalProgressCreator progressCreator;
		private readonly SizeTypeReplaceModel sizeTypeReplaceModel;
		private readonly ProtectionToolsRepository protectionToolsRepository;

		public NomenclatureViewModel(
			BaseParameters baseParameters,
			IEntityUoWBuilder uowBuilder, 
			IUnitOfWorkFactory unitOfWorkFactory, 
			INavigationManager navigation, 
			ILifetimeScope autofacScope,
			IInteractiveService interactive,
			FeaturesService featuresService,
			ProductsManagerService productsService,
			ModalProgressCreator progressCreator,
			SizeTypeReplaceModel sizeTypeReplaceModel,
			ProtectionToolsRepository protectionToolsRepository,
			IValidator validator = null) : base(uowBuilder, unitOfWorkFactory, navigation, validator)
		{
			this.featuresService = featuresService ?? throw new ArgumentNullException(nameof(featuresService));
			this.productsService = productsService;
			this.interactive = interactive ?? throw new ArgumentNullException(nameof(interactive));
			this.progressCreator = progressCreator ?? throw new ArgumentNullException(nameof(progressCreator));
			this.sizeTypeReplaceModel = sizeTypeReplaceModel ?? throw new ArgumentNullException(nameof(sizeTypeReplaceModel));
			this.protectionToolsRepository = protectionToolsRepository ?? throw new ArgumentNullException(nameof(protectionToolsRepository));
			
			var entryBuilder = 
				new CommonEEVMBuilderFactory<Nomenclature>(this, Entity, UoW, navigation, autofacScope);
			var viewModelBuilder = 
				new CommonEEVMBuilderFactory<NomenclatureViewModel>(this, this, UoW, navigation, autofacScope);

			ItemTypeEntryViewModel = entryBuilder.ForProperty(x => x.Type)
				.MakeByType()
				.Finish();
			
			var thisViewModel = new TypedParameter(typeof(NomenclatureViewModel), this);
				ProtectionToolsViewModel = autofacScope.Resolve<NomenclatureProtectionToolsViewModel>(thisViewModel);
			if(ShowServices)
				ServicesViewModel = autofacScope.Resolve<NomenclatureServicesViewModel>(thisViewModel);
			if(ShowNomenclatureSizes)
				NomenclatureSizesViewModel = autofacScope.Resolve<NomenclatureSizesViewModel>(thisViewModel);

			
			if(featuresService.Available(WorkwearFeature.Catalog) && productsService != null) {
				EntryCatalogItemsViewModel = viewModelBuilder.ForProperty(x => x.Product)
					.UseViewModelJournal<ProductJournalViewModel>()
					.UseFuncAdapter(x => productsService.GetProduct(((Product)x).CatalogId))
					.Finish();
			}
				
			Validations.Clear();
			Validations.Add(
				new ValidationRequest(Entity, 
					new ValidationContext(Entity, 
						new Dictionary<object, object> { { nameof(BaseParameters), baseParameters }, 
							{nameof(IUnitOfWork), UoW} })));
				
			Entity.PropertyChanged += Entity_PropertyChanged;

			lastSizeType = Entity.Type?.SizeType;
			lastHeightType = Entity.Type?.HeightType;
		}
		#region IDialogDocumentation
		public string DocumentationUrl => DocHelper.GetDocUrl("stock.html#nomenclatures");
		public string ButtonTooltip => DocHelper.GetEntityDocTooltip(Entity.GetType());
		#endregion
		#region EntityViewModels
		public EntityEntryViewModel<ItemsType> ItemTypeEntryViewModel;
		public EntityEntryViewModel<ProductResponse> EntryCatalogItemsViewModel;
		#endregion
		#region Свойства
		private ProductResponse product;
		public ProductResponse Product {
			get {
				if(product == null && Entity.CatalogId != null) {
					product = productsService.GetProduct(Entity.CatalogId);
				}
				return product;
			}
			set {
				Entity.CatalogId = value?.CatalogId; //Сначала устанавливаем CatalogId, чтобы при очистке поле не восстанавливалось.
				SetField(ref product, value);
			}
		}
		private int currentTab = 0;
		public virtual int CurrentTab {
			get => currentTab;
			set => SetField(ref currentTab, value);
		}

		public string UsedCurrency => CurrencyWorks.CurrencyShortName;

		public virtual int ServiceLifeDays {
			get => Entity.ServiceLifeDays ?? 0;
			set => Entity.ServiceLifeDays = value == 0 ? (int?)null : value;
		}

		public virtual bool Archival {
			get => Entity.Archival;
			set {
				if(Entity.Archival == value)
					return;
				if(value && Entity.Id != 0) {
					var supplyProtectionTools = protectionToolsRepository.GetProtectionToolsWithSupplyNomenclature(UoW, Entity);
					if(supplyProtectionTools.Any()) {
						//Если пользователь может менять закупаемые номенклатуры явно запрещаем архивировать
						if(featuresService.Available(WorkwearFeature.StockForecasting) || featuresService.Available(WorkwearFeature.ExportExcel)) {
							interactive.ShowMessage(ImportanceLevel.Warning,
								"Номенклатура указана закупаемой в номенклатурах нормы:" +
								String.Concat(supplyProtectionTools.Select(x => $"\n* {x.Name}")) +
								"\nПеред архивацией выберите в них другую закупаемую номенклатуру.");
							OnPropertyChanged();
							return;
						}
						//Если пользователю сейчас функция недоступна просто очищаем, чтобы не блочить архивацию
						foreach(var protectionTools in supplyProtectionTools) {
							if(DomainHelper.EqualDomainObjects(protectionTools.SupplyNomenclatureUnisex, Entity))
								protectionTools.SupplyNomenclatureUnisex = null;
							if(DomainHelper.EqualDomainObjects(protectionTools.SupplyNomenclatureMale, Entity))
								protectionTools.SupplyNomenclatureMale = null;
							if(DomainHelper.EqualDomainObjects(protectionTools.SupplyNomenclatureFemale, Entity))
								protectionTools.SupplyNomenclatureFemale = null;
							UoW.Save(protectionTools);
						}
					}
				}
				Entity.Archival = value;
			}
		}
		#endregion
		#region ChildrenViewModels	
		public NomenclatureProtectionToolsViewModel ProtectionToolsViewModel;
		public NomenclatureServicesViewModel ServicesViewModel;
		public NomenclatureSizesViewModel NomenclatureSizesViewModel;
		#endregion
		#region Visible
		public bool VisibleClothesSex => true; //Поле стало в базе обязательным для всех номенклатур.

		public bool VisibleSaleCost => featuresService.Available(WorkwearFeature.Selling);
		public bool VisibleRentCost => featuresService.Available(WorkwearFeature.Rent);
		public bool VisibleRating => Entity.Rating != null && featuresService.Available(WorkwearFeature.Ratings);
		public bool VisibleBarcode => featuresService.Available(WorkwearFeature.Barcodes);
		public bool VisibleWashable => featuresService.Available(WorkwearFeature.ClothingService);
		public bool ShowServices => featuresService.Available(WorkwearFeature.ClothingService);
		public bool ShowNomenclatureSizes => featuresService.Available(WorkwearFeature.StockForecasting);
		public bool VisibleCatalogId => featuresService.Available(WorkwearFeature.Catalog);
		#endregion
		#region Sensitive
		public bool SensitiveOpenMovements => Entity.Id > 0;
		#endregion
		#region Data
		public string ClothesSexLabel => "Пол: ";
		public string RatingLabel => Entity.Rating?.ToString("F1");
		public string RatingButtonLabel => Entity.RatingCount != null ? NumberToTextRus.FormatCase(Entity.RatingCount.Value, "Посмотреть {0} отзыв", "Посмотреть {0} отзыва", "Посмотреть {0} отзывов") : String.Empty;
		#endregion
		#region Actions
		public void OpenMovements() {
			NavigationManager.OpenViewModel<StockMovementsJournalViewModel>(this,
					addingRegistrations: builder => builder.RegisterInstance(Entity));
		}

		public void OpenRating() {
			var page = NavigationManager.OpenViewModel<RatingsViewModel, Nomenclature>(this, Entity);
		}
		#endregion
		#region Внешние дейстия
		public void CopyFrom(int nomenclatureId) {
			var nomenclature = UoW.GetById<Nomenclature>(nomenclatureId);
			Entity.CopyFrom(nomenclature);
		}
		#endregion
		
		private SizeType lastSizeType;
		private SizeType lastHeightType;
		public override bool Save() {
			if(!Validate())
				return false;
			//Обрабатываем размеры
			if(Entity.Id != 0 && ((lastSizeType != null && !lastSizeType.IsSame(Entity.Type.SizeType)) || (lastHeightType != null && !lastHeightType.IsSame(Entity.Type.HeightType)))) {
				if(!sizeTypeReplaceModel.TryReplaceSizes(UoW, interactive, progressCreator, new []{Entity}, Entity.Type.SizeType, Entity.Type.HeightType))
					return false;
			}
			
			UoW.Save(Entity);
			UoW.Commit();
			lastSizeType = Entity.Type.SizeType;
			lastHeightType = Entity.Type.HeightType;
			return true;
		}
		private void Entity_PropertyChanged(object sender, PropertyChangedEventArgs e) {
			if(e.PropertyName == nameof(Entity.ServiceLifeDays))
				OnPropertyChanged(nameof(ServiceLifeDays));
			if(e.PropertyName == nameof(Entity.Archival))
				OnPropertyChanged(nameof(Archival));
			if (e.PropertyName != nameof(Entity.Type)) return;
			if (Entity.Type != null && String.IsNullOrWhiteSpace(Entity.Name))
				Entity.Name = Entity.Type.Name;

			OnPropertyChanged(nameof(VisibleClothesSex));
			OnPropertyChanged(nameof(ClothesSexLabel));
		}
	}
}
