using System;
using NUnit.Framework;
using Workwear.Domain.Operations;
using Workwear.Domain.Stock;
using Workwear.Domain.Stock.Documents;

namespace Workwear.Test.Domain.Stock.Documents {
	[TestFixture]
	public class ReturnOverNormTest {
		[Test(Description = "Проверяет износ при возврате выдачи сверх нормы.")]
		[TestCase(100, 0.25, 0.45)]
		[TestCase(100, 1.25, 1.45)] //штатная в этом процессе ситуация с перееизносом
		[TestCase(null, 0.25, 0.25)]
		public void OverNormReturn(int? serviceLifeDays, decimal initialWear, decimal expectedWear) {
			var nomenclature = new Nomenclature { LifeDays = serviceLifeDays };
			var issue = new OverNormOperation {
				Nomenclature = nomenclature,
				OperationTime = new DateTime(2026, 4, 1, 13, 0, 0),
				WearPercent = initialWear,
				WarehouseOperation = new WarehouseOperation { Nomenclature = nomenclature, ExpenseWarehouse = new Warehouse(), WearPercent = initialWear }
			};
			var document = new Return { Date = new DateTime(2026, 4, 21) };
			var item = document.AddItem(issue, 1);

			Assert.That(item.WearPercent, Is.EqualTo(expectedWear));
			Assert.That(item.WarehouseOperation.WearPercent, Is.EqualTo(expectedWear));
		}
	}
}
