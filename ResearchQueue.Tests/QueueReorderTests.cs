using System;
using System.Collections.Generic;
using System.Linq;
using PeterHan.ResearchQueue;
using Xunit;

namespace ResearchQueue.Tests {
	public class QueueReorderTests {
		// Graph: A -> B -> D, A -> C, E independent, F needs E and C
		private static readonly Dictionary<string, string[]> G = new Dictionary<string, string[]> {
			["A"] = new string[0],
			["B"] = new[] { "A" },
			["C"] = new[] { "A" },
			["D"] = new[] { "B" },
			["E"] = new string[0],
			["F"] = new[] { "E", "C" },
		};

		private static IEnumerable<string> Pre(string t) => G[t];

		private static string Run(string queue, int from, int to) =>
			string.Concat(QueueReorder.Move(queue.Select(c => c.ToString()).ToList(), from, to, Pre));

		[Fact]
		public void NoOpWhenTargetIsSource() => Assert.Equal("AEBCDF", Run("AEBCDF", 2, 2));

		[Fact]
		public void UpWithoutPrerequisitesPassed() =>
			// E has no prerequisites: plain move to the top
			Assert.Equal("EABCDF", Run("AEBCDF", 1, 0));

		[Fact]
		public void UpStacksPrerequisitesAboveInsertionPoint() =>
			// Move D (index 4) to slot 1: B is passed and comes along, A stays above (slot 0)
			Assert.Equal("ABDECF", Run("AECBDF", 4, 1));

		[Fact]
		public void UpToTopBringsWholeChain() =>
			// Move F to the top: needs E and C, C needs A; all stack above it in queue order
			Assert.Equal("AECFBD", Run("AEBCDF", 5, 0));

		[Fact]
		public void DownPushesDependentsBelow() =>
			// Move B (index 1) to the end: D depends on it and follows it down
			Assert.Equal("ACEFBD", Run("ABDCEF", 1, 5));

		[Fact]
		public void DownOnlyTakesDependentsItPasses() =>
			// Move A down one slot past E: nothing that depends on A is passed
			Assert.Equal("EABCDF", Run("AEBCDF", 0, 1));

		[Fact]
		public void DownTransitiveDependents() =>
			// Move A to index 2 (after B): passes E and B; B follows A, D is not passed
			Assert.Equal("EABDCF", Run("AEBDCF", 0, 2));

		[Fact]
		public void TargetIsClamped() => Assert.Equal(Run("AEBCDF", 1, 0), Run("AEBCDF", 1, -5));

		[Fact]
		public void InputIsNotModified() {
			var q = new List<string> { "A", "E", "B" };
			QueueReorder.Move(q, 1, 0, Pre);
			Assert.Equal(new[] { "A", "E", "B" }, q);
		}

		[Fact]
		public void ChainMatchesMove() {
			var q = "AEBCDF".Select(c => c.ToString()).ToList();
			Assert.Equal(new HashSet<string> { "A", "C", "E" }, QueueReorder.GetChain(q, 5, 0, Pre));
		}

		[Theory]
		[InlineData(0, 0, 0)]
		[InlineData(2, 0, 0)]
		[InlineData(2, 2, 2)]
		[InlineData(2, 3, 2)]
		[InlineData(2, 6, 5)]
		public void SlotToIndex(int from, int slot, int expected) =>
			Assert.Equal(expected, QueueReorder.SlotToIndex(from, slot));

		/// <summary>
		/// Random DAGs, random valid queues, every (from, to) pair: the result must be a
		/// permutation, a valid order, keep untouched items in relative order, and keep the
		/// moved item adjacent to its chain.
		/// </summary>
		[Fact]
		public void RandomisedInvariants() {
			var rng = new Random(12345);
			for (int round = 0; round < 300; round++) {
				int n = rng.Next(1, 12);
				var pre = new Dictionary<int, List<int>>();
				for (int i = 0; i < n; i++) {
					pre[i] = new List<int>();
					for (int j = 0; j < i; j++)
						if (rng.NextDouble() < 0.25)
							pre[i].Add(j);
				}
				// Random topological order of the nodes
				var queue = new List<int>();
				var remaining = new HashSet<int>(Enumerable.Range(0, n));
				while (remaining.Count > 0) {
					var ready = remaining.Where(x => pre[x].All(p => !remaining.Contains(p))).ToList();
					var pick = ready[rng.Next(ready.Count)];
					queue.Add(pick);
					remaining.Remove(pick);
				}
				for (int from = 0; from < n; from++)
					for (int to = 0; to < n; to++)
						CheckMove(queue, from, to, x => pre[x]);
			}
		}

		private static void CheckMove(List<int> queue, int from, int to, Func<int, IEnumerable<int>> pre) {
			var result = QueueReorder.Move(queue, from, to, pre);
			var chain = QueueReorder.GetChain(queue, from, to, pre);
			int item = queue[from];
			string ctx = $"queue=[{string.Join(",", queue)}] from={from} to={to} result=[{string.Join(",", result)}]";
			Assert.True(result.OrderBy(x => x).SequenceEqual(queue.OrderBy(x => x)), "permutation " + ctx);
			var pos = new Dictionary<int, int>();
			for (int i = 0; i < result.Count; i++) pos[result[i]] = i;
			foreach (var x in result)
				foreach (var p in pre(x))
					Assert.True(pos[p] < pos[x], "valid order " + ctx);
			// Untouched items keep relative order
			var stay = queue.Where(x => x != item && !chain.Contains(x)).ToList();
			Assert.Equal(stay, result.Where(x => x != item && !chain.Contains(x)).ToList());
			// Moved block is contiguous and in original order
			var block = queue.Where(x => x == item || chain.Contains(x)).ToList();
			int start = pos[block[0]];
			Assert.Equal(block, result.Skip(start).Take(block.Count).ToList());
			if (to < from) {
				// Up: the item is last in the block and the block starts at the target slot
				Assert.Equal(item, block[block.Count - 1]);
				Assert.Equal(to, start);
			} else if (to > from) {
				// Down: the item leads the block, which sits after every passed non-chain item
				Assert.Equal(item, block[0]);
				int passedStay = queue.Skip(from + 1).Take(to - from).Count(x => !chain.Contains(x));
				Assert.Equal(from + passedStay, start);
			} else
				Assert.Equal(queue, result);
		}
	}
}
