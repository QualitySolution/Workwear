using System;
using NUnit.Framework;
using Workwear.Domain.Operations;
using Workwear.Domain.Stock;
using Workwear.Domain.Stock.Documents;

namespace Workwear.Test.Domain.Stock.Documents {
	[TestFixture]
	public class ReturnDutyNormTest {
		[TestCase(30, true, 0.40)]
		[TestCase(30, false, 0.75)]
		[TestCase(null, true, 0.40)]
		[TestCase(null, false, 0.25)]
		public void AddItem_CalculatesWearOnReturnAndWriteoffDate(int? serviceLifeDays, bool hasNormExpiry, decimal expectedWear) {
			var start = new DateTime(2026, 4, 1);
			var issue = new DutyNormIssueOperation {
				Nomenclature = new Nomenclature { LifeDays = serviceLifeDays },
				OperationTime = start.AddDays(-3),
				StartOfUse = start,
				ExpiryByNorm = hasNormExpiry ? start.AddDays(75) : (DateTime?)null,
				WearPercent = 0.25m,
				Issued = 1
			};
			var document = new Return { Date = start.AddDays(15) };

			var item = document.AddItem(issue, 1);

			Assert.That(item.WearPercent, Is.EqualTo(expectedWear));
			var writeoff = new Writeoff { Date = document.Date };
			Assert.That(writeoff.AddItem(issue, 1).WearPercent, Is.EqualTo(expectedWear));
		}
	}
}
