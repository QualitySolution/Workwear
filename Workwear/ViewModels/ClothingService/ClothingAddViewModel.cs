using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using QS.Dialog;
using QS.DomainModel.Entity;
using QS.DomainModel.UoW;
using QS.Extensions.Observable.Collections.List;
using QS.Navigation;
using QS.Services;
using QS.Validation;
using QS.ViewModels.Dialog;
using QS.ViewModels.Extension;
using Workwear.Domain.ClothingService;
using Workwear.Domain.Company;
using Workwear.Domain.Stock;
using Workwear.Domain.Stock.Documents;
using Workwear.Repository.Stock;
using Workwear.Models.Operations;
using Workwear.Tools.Sizes;
using Workwear.ViewModels.Postomats;
using Workwear.ViewModels.Stock;
using Workwear.ViewModels.Stock.Documents;

namespace Workwear.ViewModels.ClothingService {
	public class ClothingAddViewModel : UowDialogViewModelBase, IWindowDialogSettings {
		private readonly IUserService userService;
		private readonly BarcodeRepository barcodeRepository;
		private readonly Dictionary<string, (string title, Action<object> action)> actionBarcodes;
		private readonly PostomatDocumentViewModel postomatDocVM;
		private readonly OverNormViewModel overNormDocVM;
		private readonly ReturnViewModel returnDocVM;
		private readonly WriteOffViewModel writeoffDocVM;
		private readonly WarehouseTransferViewModel transferDocVM;
		private readonly OverNormItem overNormItem;
		private AddGtinNode pendingGtin;
		public bool AllowUnmarked { get; }
		public BarcodeInfoViewModel BarcodeInfoViewModel { get; }

		public ClothingAddViewModel(
			BarcodeRepository barcodeRepository,
			BarcodeInfoViewModel barcodeInfoViewModel,
			IUnitOfWorkFactory unitOfWorkFactory,
			INavigationManager navigation,
			//Следующие 5 моделей по сути являются обязательными, вернее обязательна одна из них, но стальные должны быть принудительно переданы как null чтобы их не сознавал DI
			PostomatDocumentViewModel postomatDocVm,
			OverNormViewModel overNormDocVm,
			ReturnViewModel returnDocVm,
			WriteOffViewModel writeoffDocVm,
			WarehouseTransferViewModel transferDocVm,
			IValidator validator = null,
			string UoWTitle = null,
			UnitOfWorkProvider unitOfWorkProvider = null,
			bool allowUnmarked = false)
			: base(unitOfWorkFactory, navigation, validator, UoWTitle, unitOfWorkProvider)
		{
			BarcodeInfoViewModel = barcodeInfoViewModel ?? throw new ArgumentNullException(nameof(barcodeInfoViewModel));
			this.barcodeRepository = barcodeRepository ?? throw new ArgumentNullException(nameof(barcodeRepository));
			barcodeInfoViewModel.ActionBarcodes = SetActionBarcodes();

			this.postomatDocVM = postomatDocVm;
			this.overNormDocVM = overNormDocVm;
			this.returnDocVM = returnDocVm;
			this.writeoffDocVM = writeoffDocVm;
			this.transferDocVM = transferDocVm;
			overNormItem = overNormDocVm?.SelectedItem;
			AllowUnmarked = allowUnmarked && overNormItem != null && overNormDocVM.Entity.Warehouse != null
				&& overNormDocVM.OverNormModel.CanUseWithoutBarcodes;
			if(AllowUnmarked)
				BarcodeInfoViewModel.TryAddByGtin = TryAddByGtin;
			_ = UoW; //Дёргаем, чтобы заполнился провайдер
			Title = "Добавить в документ";
			BarcodeInfoViewModel.PropertyChanged += BarcodeInfoViewModelOnPropertyChanged;
		}

		
		#region Cвойства 
		private ServiceClaim activeClaim;
		[PropertyChangedAlso(nameof(CanAdd))]
		public virtual ServiceClaim ActiveClaim {
			get => activeClaim;
			set => SetField(ref activeClaim, value);
		}

		private IObservableList<AddMarkNode> items = new ObservableList<AddMarkNode>();
		public virtual IObservableList<AddMarkNode> Items {
			get { return items; }
			set { SetField(ref items, value); }
		}

		public virtual IEnumerable<ServiceClaim> Claims =>
			Items.OfType<AddMarkServiceClaimNode>().Where(x => x.Add).Select(x => x.Claim);
		public virtual IEnumerable<ServiceClaim> InDocClaims =>
			postomatDocVM?.Entity.Items.Select(x => x.ServiceClaim).ToList()
			?? returnDocVM?.Entity.Items.Where(x => x.ServiceClaim != null).Select(x => x.ServiceClaim).ToList()
			?? Enumerable.Empty<ServiceClaim>();
		public virtual IEnumerable<Barcode> ScannedBarcodes =>
			Items.OfType<AddMarkBarcodeNode>().Where(x => x.Add).Select(x => x.Barcode);
		public virtual bool AutoAdd { get; set; } = true;
		public virtual bool CanAdd {
			get {
				if(pendingGtin != null)
					return true;
				if(overNormDocVM != null)
					return BarcodeInfoViewModel.Barcode != null
					       && string.IsNullOrEmpty(BarcodeInfoViewModel.LabelInfo)
					       && !Items.OfType<AddMarkBarcodeNode>().Any(x => x.Barcode.Id == BarcodeInfoViewModel.Barcode.Id);
				if(postomatDocVM != null || (returnDocVM != null && ActiveClaim != null))
					return ActiveClaim != null
					       && !Items.OfType<AddMarkServiceClaimNode>().Any(x => DomainHelper.EqualDomainObjects(x.Claim, ActiveClaim))
					       && !InDocClaims.Any(c => DomainHelper.EqualDomainObjects(c, ActiveClaim))
					       && returnDocVM?.Entity.FindItemByBarcode(ActiveClaim.Barcode) == null;
				if(returnDocVM != null)
					return BarcodeInfoViewModel.Barcode != null
					       && string.IsNullOrEmpty(BarcodeInfoViewModel.LabelInfo)
					       && !Items.OfType<AddMarkBarcodeNode>().Any(x => x.Barcode.Id == BarcodeInfoViewModel.Barcode.Id);
				if(writeoffDocVM != null)
					return BarcodeInfoViewModel.Barcode != null
					       && string.IsNullOrEmpty(BarcodeInfoViewModel.LabelInfo)
					       && !Items.OfType<AddMarkBarcodeNode>().Any(x => x.Barcode.Id == BarcodeInfoViewModel.Barcode.Id);
				if(transferDocVM != null)
					return BarcodeInfoViewModel.Barcode != null
					       && string.IsNullOrEmpty(BarcodeInfoViewModel.LabelInfo)
					       && !Items.OfType<AddMarkBarcodeNode>().Any(x => x.Barcode.Id == BarcodeInfoViewModel.Barcode.Id);
				return false;
			}
		}
		#endregion

		#region Методы
		private void BarcodeInfoViewModelOnPropertyChanged(object sender, PropertyChangedEventArgs e) {
			if(nameof(BarcodeInfoViewModel.Barcode) != e.PropertyName)
				return;
			
			pendingGtin = null;
			var barcode = BarcodeInfoViewModel.Barcode;
			if(barcode == null) {
				ActiveClaim = null;
				BarcodeInfoViewModel.LabelInfo = "Не найдено";
				OnPropertyChanged(nameof(CanAdd));
				return;
			}

			if(overNormDocVM != null) {
				if(Items.OfType<AddMarkBarcodeNode>().Any(x => x.Barcode.Id == barcode.Id)) {
					BarcodeInfoViewModel.LabelInfo = $"Спецодежда {barcode.Title} уже в списке.";
					return;
				}

				var error = overNormDocVM.ValidateBarcodeForScan(barcode);
				if(error != null) {
					BarcodeInfoViewModel.LabelInfo = error;
					return;
				}

				BarcodeInfoViewModel.LabelInfo = null;
				if(AutoAdd)
					Items.Add(new AddMarkBarcodeNode(barcode, overNormItem?.Employee));
				
				OnPropertyChanged(nameof(CanAdd));
				return;
			}

			if(writeoffDocVM != null) {
				if(Items.OfType<AddMarkBarcodeNode>().Any(x => x.Barcode.Id == barcode.Id)) {
					BarcodeInfoViewModel.LabelInfo = $"Метка {barcode.Title} уже в списке.";
					return;
				}

				var writeoffError = writeoffDocVM.ValidateBarcodeForScan(barcode);
				if(writeoffError != null) {
					BarcodeInfoViewModel.LabelInfo = writeoffError;
					return;
				}

				BarcodeInfoViewModel.LabelInfo = null;
				if(AutoAdd)
					Items.Add(new AddMarkBarcodeNode(barcode, BarcodeInfoViewModel.Employee));

				OnPropertyChanged(nameof(CanAdd));
				return;
			}

			if(transferDocVM != null) {
				if(Items.OfType<AddMarkBarcodeNode>().Any(x => x.Barcode.Id == barcode.Id)) {
					BarcodeInfoViewModel.LabelInfo = $"Метка {barcode.Title} уже в списке.";
					return;
				}

				var transferError = transferDocVM.ValidateBarcodeForScan(barcode);
				if(transferError != null) {
					BarcodeInfoViewModel.LabelInfo = transferError;
					return;
				}

				BarcodeInfoViewModel.LabelInfo = null;
				if(AutoAdd)
					Items.Add(new AddMarkBarcodeNode(barcode, null));

				OnPropertyChanged(nameof(CanAdd));
				return;
			}

			if(postomatDocVM != null || returnDocVM != null) {
				ActiveClaim = barcodeRepository.GetActiveServiceClaimFor(barcode);
				if(ActiveClaim != null) {
					var canAdd = CanAdd;
					BarcodeInfoViewModel.LabelInfo = canAdd ? null : "Спецодежда уже добавлена.";
					if(canAdd && AutoAdd)
						Items.Add(new AddMarkServiceClaimNode(ActiveClaim));
					OnPropertyChanged(nameof(CanAdd));
					return;
				}

				if(Items.OfType<AddMarkBarcodeNode>().Any(x => x.Barcode.Id == barcode.Id)) {
					BarcodeInfoViewModel.LabelInfo = $"Метка {barcode.Title} уже в списке.";
					return;
				}

				var error = returnDocVM.ValidateBarcodeForScan(barcode);
				if(error != null) {
					BarcodeInfoViewModel.LabelInfo = error;
					return;
				}

				BarcodeInfoViewModel.LabelInfo = null;
				if(AutoAdd)
					Items.Add(new AddMarkBarcodeNode(barcode, BarcodeInfoViewModel.Employee));

				OnPropertyChanged(nameof(CanAdd));
			}
		}

		private bool TryAddByGtin(string gtin) {
			pendingGtin = null;
			var matches = overNormDocVM.UoW.Session.QueryOver<Nomenclature>()
				.Where(x => x.Gtin == gtin).Take(2).List();
			if(matches.Count != 1) {
				OnPropertyChanged(nameof(CanAdd));
				if(matches.Count == 0)
					return false;
				BarcodeInfoViewModel.LabelInfo = "Этот GTIN указан у нескольких номенклатур.";
				return true;
			}

			var nomenclature = matches[0];
			if(nomenclature.UseBarcode) {
				BarcodeInfoViewModel.LabelInfo = "Эта номенклатура требует маркировки. Воспользуйтесь документом «Маркировка».";
				OnPropertyChanged(nameof(CanAdd));
				return true;
			}
			var variants = overNormDocVM.GetUnmarkedBalances(nomenclature);
			pendingGtin = new AddGtinNode(nomenclature, overNormItem.Employee, variants);
			BarcodeInfoViewModel.LabelInfo = variants.Count > 0 ? nomenclature.Name : $"{nomenclature.Name} — нет свободного остатка на складе.";
			if(AutoAdd)
				AddClaim();
			OnPropertyChanged(nameof(CanAdd));
			return true;
		}

		public void Accept() {
			var groups = Items.OfType<AddGtinNode>().Where(x => x.Add).GroupBy(x => x.SelectedBalance?.Position).ToList();
			foreach(var group in groups) {
				if(group.Key == null || group.Count() > group.First().SelectedBalance.Amount) {
					BarcodeInfoViewModel.LabelInfo = $"Для «{group.First().NomenclatureText}» выберите доступный остаток или снимите галочку.";
					return;
				}
			}
			foreach(var group in groups)
				overNormDocVM.AddUnmarked(overNormItem, group.First().SelectedBalance, group.Count());
			postomatDocVM?.AddItems(Claims);
			returnDocVM?.AddItems(Claims);
			foreach(var barcode in ScannedBarcodes.ToList()) {
				overNormDocVM?.AddBarcode(overNormItem, barcode);
				returnDocVM?.AddBarcode(barcode);
				writeoffDocVM?.AddBarcode(barcode);
				transferDocVM?.AddBarcode(barcode);
			}
			Close(false, CloseSource.Save);
		}

		public void AddClaim() {
			if(returnDocVM != null && !CanAdd)
				return;

			if(pendingGtin != null) {
				Items.Add(pendingGtin);
				pendingGtin = null;
				OnPropertyChanged(nameof(CanAdd));
				return;
			}
			if(overNormDocVM != null) {
				if(BarcodeInfoViewModel.Barcode != null)
					Items.Add(new AddMarkBarcodeNode(BarcodeInfoViewModel.Barcode, overNormItem?.Employee));
				return;
			}
			if(returnDocVM != null && ActiveClaim == null) {
				Items.Add(new AddMarkBarcodeNode(BarcodeInfoViewModel.Barcode, BarcodeInfoViewModel.Employee));
				OnPropertyChanged(nameof(CanAdd));
				return;
			}
			if(writeoffDocVM != null) {
				if(BarcodeInfoViewModel.Barcode != null)
					Items.Add(new AddMarkBarcodeNode(BarcodeInfoViewModel.Barcode, BarcodeInfoViewModel.Employee));
				return;
			}
			if(transferDocVM != null) {
				if(BarcodeInfoViewModel.Barcode != null)
					Items.Add(new AddMarkBarcodeNode(BarcodeInfoViewModel.Barcode, null));
				return;
			}
			Items.Add(new AddMarkServiceClaimNode(ActiveClaim));
			OnPropertyChanged(nameof(CanAdd));
		}

		private Dictionary<string, (string, Action)> SetActionBarcodes() {
			//Полный список в ClothingMoveViewModel
			return new Dictionary<string, (string, Action)>() {
				["2000000000206"] = ("Применить", () => Accept()),
				["2000000000213"] = ("Добавить", () => AddClaim()),
			};
		}

		#endregion
		
		
		#region IWindowDialogSettings implementation
		public bool IsModal { get; } = true;
		public bool EnableMinimizeMaximize { get; } = false;
		public bool Resizable { get; } = true;
		public bool Deletable { get; } = true;
		public WindowGravity WindowPosition { get; } = WindowGravity.Center;
		
		#endregion
	}

	public abstract class AddMarkNode {
		public bool Add { get; set; } = true;
		public abstract string BarcodeText { get; }
		public abstract string EmployeeText { get; }
		public abstract string NomenclatureText { get; }
		public abstract string SizeText { get; }
		public StockBalance SelectedBalance { get; set; }
	}

	public class AddGtinNode : AddMarkNode {
		public AddGtinNode(Nomenclature nomenclature, EmployeeCard employee, IList<StockBalance> variants) {
			BarcodeText = nomenclature.Gtin;
			NomenclatureText = nomenclature.Name;
			EmployeeText = employee.ShortName;
			Variants = variants;
			SelectedBalance = variants.Count == 1 ? variants[0] : null;
			Add = variants.Count > 0;
		}

		public IList<StockBalance> Variants { get; }
		public override string BarcodeText { get; }
		public override string NomenclatureText { get; }
		public override string EmployeeText { get; }
		public override string SizeText => null;
	}

	public class AddMarkServiceClaimNode : AddMarkNode {
		public AddMarkServiceClaimNode(ServiceClaim claim) {
			Claim = claim;
		}

		public ServiceClaim Claim { get; }
		public override string BarcodeText => Claim.Barcode.Title;
		public override string EmployeeText => Claim.Employee?.ShortName;
		public override string NomenclatureText => Claim.Barcode.Nomenclature.Name;
		public override string SizeText => SizeService.SizeTitle(Claim.Barcode.Size, Claim.Barcode.Height);
	}

	public class AddMarkBarcodeNode : AddMarkNode {
		public AddMarkBarcodeNode(Barcode barcode, EmployeeCard employee) {
			Barcode = barcode;
			Employee = employee;
		}

		public Barcode Barcode { get; }
		public EmployeeCard Employee { get; }
		public override string BarcodeText => Barcode.Title;
		public override string EmployeeText => Employee?.ShortName;
		public override string NomenclatureText => Barcode.Nomenclature.Name;
		public override string SizeText => SizeService.SizeTitle(Barcode.Size, Barcode.Height);
	}
}
