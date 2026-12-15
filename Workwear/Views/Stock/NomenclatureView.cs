using System;
using Gamma.Binding.Converters;
using Gtk;
using NLog;
using QS.Utilities;
using QS.Views.Dialog;
using QS.Views.Resolve;
using Workwear.Domain.Sizes;
using Workwear.Domain.Stock;
using Workwear.ViewModels.Stock;

namespace Workwear.Views.Stock {
	public partial class NomenclatureView : EntityDialogViewBase<NomenclatureViewModel, Nomenclature>
	{
		private static Logger logger = LogManager.GetCurrentClassLogger();

		public NomenclatureView(NomenclatureViewModel viewModel, IGtkViewResolver viewResolver) : base(viewModel)
		{
			this.Build();
			ConfigureDlg(viewResolver);
			CommonButtonSubscription();
			ybuttonratingDetails.Clicked += ButtonRatingDetailsOnClicked;
		}

		private void ConfigureDlg(IGtkViewResolver viewResolver)
		{
			yentryNumber.Binding
				.AddBinding(Entity, e => e.Number, w => w.Text).InitializeFromSource();
			yentryGTIN.Binding
				.AddBinding(Entity, e => e.Gtin, w => w.Text).InitializeFromSource();
			yentryAdditionalInfo.Binding
				.AddBinding(Entity, e => e.AdditionalInfo, w => w.Text).InitializeFromSource();
			yentryProtectionProperties.Binding
				.AddBinding(Entity, e => e.ProtectionProperties, w => w.Text).InitializeFromSource();
			yentryProtectionClass.Binding
				.AddBinding(Entity, e => e.ProtectionСlass, w => w.Text).InitializeFromSource();
			yspinbutton_life_days.Binding
				.AddBinding(ViewModel, vm => vm.LifeDays, w => w.ValueAsInt).InitializeFromSource();
			yspinbuttonWeight.Binding
				.AddBinding(Entity, e => e.Weight, w => w.ValueAsInt).InitializeFromSource();
			ylabelCatalogId.Binding
				.AddBinding(ViewModel, vm => vm.VisibleCatalogId, w => w.Visible).InitializeFromSource();
			yentryItemsCatalogId.Binding
				.AddBinding(ViewModel, vm => vm.VisibleCatalogId, w => w.Visible).InitializeFromSource();
			yentryName.Binding
				.AddBinding (Entity, e => e.Name, w => w.Text).InitializeFromSource ();
			ycomboClothesSex.ItemsEnum = typeof(ClothesSex);
			ycomboClothesSex.Binding
				.AddBinding (Entity, e => e.Sex, w => w.SelectedItem).InitializeFromSource ();
			ycomboClothesSex.Binding
				.AddBinding(ViewModel, vm => vm.VisibleClothesSex, w => w.Visible).InitializeFromSource();
			ylabelClothesSex.Binding
				.AddSource(ViewModel).AddBinding(vm => vm.VisibleClothesSex, w => w.Visible)
				.AddBinding(vm => vm.ClothesSexLabel, w => w.LabelProp).InitializeFromSource();
			ytextComment.Binding
				.AddBinding(Entity, e => e.Comment, w => w.Buffer.Text).InitializeFromSource();
			ycheckArchival.Binding
				.AddBinding(ViewModel, vm => vm.Archival, w => w.Active).InitializeFromSource();
			labelSaleCost.Visible = ViewModel.VisibleSaleCost;
			yspinbuttonSaleCost.Visible = ylabel_Currency1.Visible = ViewModel.VisibleSaleCost;
			ylabel_Currency1.Binding.AddBinding(ViewModel, vm => vm.UsedCurrency, w => w.LabelProp).InitializeFromSource();
			yspinbuttonSaleCost.Binding
				.AddBinding(Entity, e => e.SaleCost, w=> w.ValueAsDecimal, new NullToZeroConverter()).InitializeFromSource();
			labelSaleRent.Visible = ylabel_Currency2.Visible = ViewModel.VisibleRentCost;
			ylabel_Currency2.Binding.AddBinding(ViewModel, vm => vm.UsedCurrency, w => w.LabelProp).InitializeFromSource();
			yspinbuttonRentCost.Visible = ViewModel.VisibleRentCost;
			yspinbuttonRentCost.Binding
				.AddBinding(Entity, e => e.RentCost, w => w.ValueAsDecimal, new NullToZeroConverter()).InitializeFromSource();
			ybuttonratingDetails.Binding
				.AddSource(ViewModel)
					.AddBinding(vm => vm.VisibleRating, w => w.Visible)
					.AddBinding(vm => vm.RatingButtonLabel, w => w.Label).InitializeFromSource();
			ylabel1.Binding
				.AddBinding(ViewModel, vm => vm.VisibleRating, w => w.Visible).InitializeFromSource();
			ylabelAvgRating.Binding
				.AddSource(ViewModel)
				.AddBinding(vm => vm.VisibleRating, w => w.Visible)
				.AddBinding(wm => wm.RatingLabel, w => w.Text).InitializeFromSource();
			ycheckBarcode.Binding
				.AddBinding(ViewModel, v => v.VisibleBarcode, w => w.Visible)
				.AddBinding(Entity, e => e.UseBarcode, w => w.Active).InitializeFromSource();
			checkWashable.Binding
				.AddBinding(ViewModel, v => v.VisibleWashable, w => w.Visible)
				.AddBinding(Entity, e => e.Washable, w => w.Active).InitializeFromSource();
			if(ViewModel.EntryCatalogItemsViewModel != null)
				yentryItemsCatalogId.ViewModel = ViewModel.EntryCatalogItemsViewModel;
			yentryItemsType.ViewModel = ViewModel.ItemTypeEntryViewModel;
			MakeMenu();
			
			tabs.AppendPage(viewResolver.Resolve(ViewModel.ProtectionToolsViewModel), "Номенклатуры норм");
			if(ViewModel.ShowServices)
				tabs.AppendPage(viewResolver.Resolve(ViewModel.ServicesViewModel), "Оказываемые услуги");
			if(ViewModel.ShowNomenclatureSizes)
            	tabs.AppendPage(viewResolver.Resolve(ViewModel.NomenclatureSizesViewModel), "Варианты размеров");
            tabs.Binding.AddBinding(ViewModel, v => v.CurrentTab, w => w.CurrentPage).InitializeFromSource();
		}

		void MakeMenu()
		{
			var menu = new Menu();
			var item = new MenuItem("Складские движения по номенклатуре");
			item.Activated += (sender, e) => ViewModel.OpenMovements();
			item.Sensitive = ViewModel.SensitiveOpenMovements;
			menu.Add(item);
			menuInternal.Menu = menu;
			menu.ShowAll();
		}
		
		private void ButtonRatingDetailsOnClicked(object sender, EventArgs e) => ViewModel.OpenRating();
	}
}
