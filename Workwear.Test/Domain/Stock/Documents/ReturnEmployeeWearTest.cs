using System;
using NUnit.Framework;
using Workwear.Domain.Operations;
using Workwear.Domain.Stock;
using Workwear.Domain.Stock.Documents;

namespace Workwear.Test.Domain.Stock.Documents {
	[TestFixture]
	public class ReturnEmployeeWearTest {
		[TestCase(true, true, 30, 15, 0.40)]
		[TestCase(true, true, 30, -1, 0.25)]
		[TestCase(true, false, 30, 15, 0.42)]
		[TestCase(false, true, 30, 15, 0.75)]
		[TestCase(false, false, 30, 15, 0.85)]
		[TestCase(false, false, null, 15, 0.25)]
		public void EmployeeReturnAndWriteoff(bool hasExpiry, bool hasStart, int? serviceLifeDays, int daysAfterStart, decimal expectedWear) {
			var start = new DateTime(2026, 4, 1);
			var issue = new EmployeeIssueOperation {
				Nomenclature = new Nomenclature { LifeDays = serviceLifeDays },
				OperationTime = start.AddDays(-3),
				StartOfUse = hasStart ? start : (DateTime?)null,
				ExpiryByNorm = hasExpiry ? start.AddDays(75) : (DateTime?)null,
				WearPercent = 0.25m,
				Issued = 1
			};
			var document = new Return { Date = start.AddDays(daysAfterStart) };

			Assert.That(document.AddItem(issue, 1).WearPercent, Is.EqualTo(expectedWear));
			var writeoff = new Writeoff { Date = document.Date };
			Assert.That(writeoff.AddItem(issue, 1).WearPercent, Is.EqualTo(expectedWear));
		}

		[TestCase(30, 0.25, 0.75)]
		[TestCase(30, 1.00, 1.50)]
		[TestCase(30, 1.25, 1.75)]
		[TestCase(null, 0.25, 0.25)]
		public void OverNormReturn(int? serviceLifeDays, decimal initialWear, decimal expectedWear) {
			var nomenclature = new Nomenclature { LifeDays = serviceLifeDays };
			var issue = new OverNormOperation {
				Nomenclature = nomenclature,
				OperationTime = new DateTime(2026, 4, 1, 13, 0, 0),
				WearPercent = initialWear,
				WarehouseOperation = new WarehouseOperation { Nomenclature = nomenclature, ExpenseWarehouse = new Warehouse(), WearPercent = initialWear }
			};
			var document = new Return { Date = issue.OperationTime.Date.AddDays(15) };
			var item = document.AddItem(issue, 1);

			Assert.That(item.WearPercent, Is.EqualTo(expectedWear));
			Assert.That(item.WarehouseOperation.WearPercent, Is.EqualTo(expectedWear));
		}
	}
}
