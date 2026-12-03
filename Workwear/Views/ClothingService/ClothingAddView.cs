using System;
using QS.Views;
using Workwear.Models.Operations;
using Workwear.ViewModels.ClothingService;

namespace Workwear.Views.ClothingService {
	public partial class ClothingAddView  : ViewBase<ClothingAddViewModel> {
		public ClothingAddView(ClothingAddViewModel viewModel) : base(viewModel) {
			this.Build();
			
			barcodeinfoview1.ViewModel = ViewModel.BarcodeInfoViewModel;

			if(ViewModel.AllowUnmarked)
				entrySearchBarcode.Changed += OnScanChanged;
			else
				entrySearchBarcode.Binding
					.AddBinding(ViewModel.BarcodeInfoViewModel, e => e.BarcodeText, w => w.Text).InitializeFromSource();
			ycheckbuttonAutoAdd.Binding
				.AddBinding(ViewModel, vm => vm.AutoAdd, w => w.Active).InitializeFromSource();
			
			treeClaims.Binding
				.AddBinding(ViewModel, vm => vm.Items, w => w.ItemsDataSource)
				.InitializeFromSource();
			treeClaims.CreateFluentColumnsConfig<AddMarkNode>()
				.AddColumn("☑").AddToggleRenderer(x => x.Add).Editing()
				.AddColumn(ViewModel.AllowUnmarked ? "Метка / GTIN" : "Метка(штрихкод)").AddReadOnlyTextRenderer(x => x.BarcodeText)
				.AddColumn("Сотрудник").AddReadOnlyTextRenderer(x => x.EmployeeText)
				.AddColumn("Номенклатура").AddReadOnlyTextRenderer(x => x.NomenclatureText)
				.AddColumn("Размер/Рост").AddReadOnlyTextRenderer(x =>  x.SizeText)
				.AddColumn("Остаток на складе").Visible(ViewModel.AllowUnmarked)
					.AddComboRenderer(x => x.SelectedBalance)
					.SetDisplayFunc(FormatBalance)
					.DynamicFillListFunc(x => (x as AddGtinNode)?.Variants ?? Array.Empty<StockBalance>())
					.AddSetter((c, x) => {
						c.Visible = x is AddGtinNode;
						c.Editable = x is AddGtinNode row && row.Variants.Count > 0;
						if(x is AddGtinNode node && node.SelectedBalance == null)
							c.Text = node.Variants.Count == 0 ? "Нет остатка" : "Выберите остаток";
					})
				.RowCells().AddSetter<Gtk.CellRendererText>((c, x) =>
					c.Foreground = x is AddGtinNode node ? (node.Variants.Count == 0 ? "red" : "blue") : null)
				.Finish();
			
			buttonAdd.Binding
				.AddBinding(ViewModel, vm => vm.CanAdd, w => w.Sensitive).InitializeFromSource();
			buttonAdd.Clicked += (sender, args) => ViewModel.AddClaim();
			buttonAccept.Clicked += (sender, args) => ViewModel.Accept();
		}
		private static string FormatBalance(StockBalance balance) => balance == null ? null :
			balance.Position.Title + " — " + balance.Position.Nomenclature.GetAmountAndUnitsText(balance.Amount);

		private uint scanTimeout;
		private Gtk.Entry scanEntry;

		private void OnScanChanged(object sender, EventArgs args) {
			if(scanEntry == null && sender is Gtk.Entry entry) {
				scanEntry = entry;
				scanEntry.Activated += OnScanActivated;
			}
			CancelScanTimeout();
			// GTIN разной длины могут начинаться с одного и того же кода.
			scanTimeout = GLib.Timeout.Add(250, () => {
				scanTimeout = 0;
				ProcessScan();
				return false;
			});
		}

		private void OnScanActivated(object sender, EventArgs args) {
			CancelScanTimeout();
			ProcessScan();
		}

		private void ProcessScan() {
			var info = ViewModel.BarcodeInfoViewModel;
			info.BarcodeText = entrySearchBarcode.Text;
			entrySearchBarcode.Text = info.BarcodeText;
		}

		private void CancelScanTimeout() {
			if(scanTimeout == 0)
				return;
			GLib.Source.Remove(scanTimeout);
			scanTimeout = 0;
		}

		protected override void OnDestroyed() {
			CancelScanTimeout();
			entrySearchBarcode.Changed -= OnScanChanged;
			if(scanEntry != null)
				scanEntry.Activated -= OnScanActivated;
			base.OnDestroyed();
		}

	}
}
