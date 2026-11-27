/*
 * Copyright 2026 Peter Han, Nick Weedon
 * Permission is hereby granted, free of charge, to any person obtaining a copy of this software
 * and associated documentation files (the "Software"), to deal in the Software without
 * restriction, including without limitation the rights to use, copy, modify, merge, publish,
 * distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the
 * Software is furnished to do so, subject to the following conditions:
 *
 * The above copyright notice and this permission notice shall be included in all copies or
 * substantial portions of the Software.
 *
 * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING
 * BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
 * NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM,
 * DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
 * FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
 */

using PeterHan.PLib.UI;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PeterHan.ResearchQueue {
	/// <summary>
	/// A panel on the right edge of the Research screen listing the research queue in
	/// order. Rows can be dragged to reorder the queue; a move carries its chain (see
	/// QueueReorder).
	/// </summary>
	internal sealed class ResearchQueuePanel : MonoBehaviour {
		/// <summary>
		/// The panel width in UI units.
		/// </summary>
		private const float WIDTH = 300.0f;

		/// <summary>
		/// The gap kept free at the top and bottom of the screen (title bar, close button
		/// and point display live there).
		/// </summary>
		private const float TOP_GAP = 70.0f, BOTTOM_GAP = 70.0f, RIGHT_GAP = 12.0f;

		private const float ROW_HEIGHT = 28.0f;

		private static readonly Color ROW_COLOR = new Color(0.24f, 0.26f, 0.34f, 1.0f);

		private static readonly Color ROW_ACTIVE_COLOR = new Color(0.30f, 0.38f, 0.52f, 1.0f);

		private static readonly Color ROW_CHAIN_COLOR = new Color(0.55f, 0.42f, 0.18f, 1.0f);

		private static readonly Color INDICATOR_COLOR = new Color(1.0f, 0.85f, 0.3f, 1.0f);

		/// <summary>
		/// The panel for the currently spawned Research screen.
		/// </summary>
		internal static ResearchQueuePanel Instance { get; private set; }

		/// <summary>
		/// Creates the panel as a child of the Research screen.
		/// </summary>
		internal static void Create(ResearchScreen screen) {
			GameObject rowsObj = null;
			var rowsPanel = new PPanel("Rows") {
				Direction = PanelDirection.Vertical, Alignment = TextAnchor.UpperLeft,
				Spacing = 2, FlexSize = Vector2.right, Margin = new RectOffset(2, 2, 2, 2),
				// A background makes the whole list area receive scroll events
				BackColor = PUITuning.Colors.DialogDarkBackground
			}.AddOnRealize(obj => rowsObj = obj);
			var root = new PPanel("ResearchQueuePanel") {
				Direction = PanelDirection.Vertical, Alignment = TextAnchor.UpperCenter,
				Spacing = 4, Margin = new RectOffset(6, 6, 6, 6), FlexSize = Vector2.one,
				// Must stay dynamic: a locked layout is sized once at build time (with an
				// empty list) and never re-laid out when the anchors resize it
				BackColor = PUITuning.Colors.DialogDarkBackground, DynamicSize = true
			}.AddChild(new PLabel("Title") {
				Text = ResearchQueueStrings.PanelTitle, TextStyle = PUITuning.Fonts.
				UILightStyle, TextAlignment = TextAnchor.MiddleCenter, FlexSize = Vector2.
				right, Margin = new RectOffset(0, 0, 2, 4)
			}).AddChild(new PScrollPane("Scroll") {
				Child = rowsPanel, ScrollHorizontal = false, ScrollVertical = true,
				AlwaysShowVertical = true, TrackSize = 8.0f, FlexSize = Vector2.one,
				BackColor = PUITuning.Colors.DialogDarkBackground
			});
			var go = root.Build();
			go.transform.SetParent(screen.transform, false);
			var rt = go.rectTransform();
			rt.anchorMin = new Vector2(1.0f, 0.0f);
			rt.anchorMax = new Vector2(1.0f, 1.0f);
			rt.pivot = new Vector2(1.0f, 0.5f);
			rt.offsetMin = new Vector2(-WIDTH - RIGHT_GAP, BOTTOM_GAP);
			rt.offsetMax = new Vector2(-RIGHT_GAP, -TOP_GAP);
			go.AddComponent<DragSink>();
			var panel = go.AddComponent<ResearchQueuePanel>();
			panel.screen = screen;
			panel.rowsParent = rowsObj;
			panel.Initialize();
			// ResearchScreen.OnSpawn ends with Show(false), before this runs
			go.SetActive(screen.IsScreenActive());
		}

		/// <summary>
		/// The Research screen that owns this panel.
		/// </summary>
		private ResearchScreen screen;

		/// <summary>
		/// The container holding the rows.
		/// </summary>
		private GameObject rowsParent;

		/// <summary>
		/// The rows, in queue order.
		/// </summary>
		private readonly List<QueueRow> rows = new List<QueueRow>();

		/// <summary>
		/// Shown when the queue is empty.
		/// </summary>
		private GameObject emptyLabel;

		/// <summary>
		/// Drawn between rows at the drop position while dragging.
		/// </summary>
		private RectTransform indicator;

		/// <summary>
		/// The translucent copy of the dragged row that follows the cursor.
		/// </summary>
		private RectTransform ghost;

		/// <summary>
		/// The queue index of the row being dragged, or -1.
		/// </summary>
		private int dragFrom = -1;

		/// <summary>
		/// The current drop slot ("insert before row n", 0 .. rows.Count).
		/// </summary>
		private int dragSlot = -1;

		/// <summary>
		/// Set when the queue changed during a drag; the rows are rebuilt on drop.
		/// </summary>
		private bool dirty;

		private int activeChangedHandle = -1, completeHandle = -1, pointsHandle = -1;

		internal bool Dragging => dragFrom >= 0;

		private void Initialize() {
			Instance = this;
			var research = Research.Instance;
			if (research != null) {
				activeChangedHandle = research.gameObject.Subscribe((int)GameHashes.
					ActiveResearchChanged, OnQueueChanged);
				pointsHandle = research.gameObject.Subscribe((int)GameHashes.
					ResearchPointsChanged, OnPointsChanged);
			}
			if (Game.Instance != null)
				completeHandle = Game.Instance.gameObject.Subscribe((int)GameHashes.
					ResearchComplete, OnQueueChanged);
			// Drop position indicator, outside the layout
			var indObj = new GameObject("DropIndicator", typeof(RectTransform), typeof(
				Image), typeof(LayoutElement));
			indObj.GetComponent<LayoutElement>().ignoreLayout = true;
			var img = indObj.GetComponent<Image>();
			img.color = INDICATOR_COLOR;
			img.raycastTarget = false;
			indicator = indObj.rectTransform();
			indicator.SetParent(rowsParent.transform, false);
			indicator.anchorMin = new Vector2(0.0f, 1.0f);
			indicator.anchorMax = new Vector2(1.0f, 1.0f);
			indicator.pivot = new Vector2(0.5f, 0.5f);
			indicator.sizeDelta = new Vector2(0.0f, 3.0f);
			indObj.SetActive(false);
			Refresh();
		}

		private void OnDestroy() {
			var research = Research.Instance;
			if (research != null) {
				research.gameObject.Unsubscribe(activeChangedHandle);
				research.gameObject.Unsubscribe(pointsHandle);
			}
			if (Game.Instance != null)
				Game.Instance.gameObject.Unsubscribe(completeHandle);
			if (Instance == this)
				Instance = null;
		}

		/// <summary>
		/// Whether the mouse is over the panel.
		/// </summary>
		internal bool IsPointerOver() {
			return isActiveAndEnabled && RectTransformUtility.RectangleContainsScreenPoint(
				transform as RectTransform, KInputManager.GetMousePos(), GetEventCamera());
		}

		private Camera GetEventCamera() {
			var canvas = GetComponentInParent<Canvas>();
			if (canvas != null)
				canvas = canvas.rootCanvas;
			return (canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay) ?
				null : canvas.worldCamera;
		}

		private void OnQueueChanged(object _) {
			if (Dragging)
				dirty = true;
			else
				Refresh();
		}

		private void OnPointsChanged(object _) {
			foreach (var row in rows)
				row.UpdateText();
		}

		/// <summary>
		/// Rebuilds the rows from the current research queue.
		/// </summary>
		internal void Refresh() {
			dirty = false;
			// Destroy is deferred to the end of the frame: deactivate first so the layout
			// drops the old rows immediately
			foreach (var row in rows)
				if (row != null) {
					row.gameObject.SetActive(false);
					Destroy(row.gameObject);
				}
			rows.Clear();
			if (emptyLabel != null) {
				emptyLabel.SetActive(false);
				Destroy(emptyLabel);
				emptyLabel = null;
			}
			var queue = ResearchQueuePatches.GetQueue();
			int n = queue?.Count ?? 0;
			for (int i = 0; i < n; i++)
				rows.Add(CreateRow(queue[i], i));
			if (n == 0)
				emptyLabel = new PLabel("Empty") {
					Text = ResearchQueueStrings.EmptyQueue, TextStyle = PUITuning.Fonts.
					UILightStyle, TextAlignment = TextAnchor.MiddleLeft, Margin = new
					RectOffset(4, 4, 4, 4), FlexSize = Vector2.right
				}.AddTo(rowsParent);
			if (emptyLabel != null)
				PUIElements.SetAnchors(emptyLabel, PUIAnchoring.Stretch, PUIAnchoring.Stretch);
			indicator.SetAsLastSibling();
			ResetRowColors();
			LayoutRebuilder.MarkLayoutForRebuild(rowsParent.rectTransform());
		}

		private QueueRow CreateRow(TechInstance inst, int index) {
			LocText nameText = null, numberText = null;
			var tech = inst.tech;
			var rowObj = new PPanel("Row_" + tech.Id) {
				Direction = PanelDirection.Horizontal, Alignment = TextAnchor.MiddleLeft,
				Spacing = 4, FlexSize = Vector2.right, Margin = new RectOffset(4, 2, 2, 2),
				BackColor = ROW_COLOR
			}.AddChild(new PLabel("Number") {
				TextStyle = PUITuning.Fonts.UILightStyle, TextAlignment = TextAnchor.
				MiddleRight, Text = "00."
			}.AddOnRealize(obj => numberText = obj.GetComponentInChildren<LocText>())).
			AddChild(new PLabel("Name") {
				TextStyle = PUITuning.Fonts.UILightStyle, TextAlignment = TextAnchor.
				MiddleLeft, FlexSize = Vector2.right, Text = tech.Name,
				ToolTip = ResearchQueueStrings.RowTooltip
			}.AddOnRealize(obj => nameText = obj.GetComponentInChildren<LocText>())).
			AddChild(new PButton("Remove") {
				Text = "X", ToolTip = ResearchQueueStrings.RemoveTooltip,
				OnClick = _ => ResearchQueuePatches.DequeueTech(tech)
			}.SetKleiPinkStyle()).AddTo(rowsParent);
			rowObj.SetMinUISize(new Vector2(0.0f, ROW_HEIGHT));
			PUIElements.SetAnchors(rowObj, PUIAnchoring.Stretch, PUIAnchoring.Stretch);
			var row = rowObj.AddComponent<QueueRow>();
			row.Init(this, inst, index, nameText, numberText);
			return row;
		}

		private void ResetRowColors() {
			for (int i = 0; i < rows.Count; i++)
				rows[i].SetColor(i == 0 ? ROW_ACTIVE_COLOR : ROW_COLOR);
		}

		internal void ZoomTo(Tech tech) {
			if (screen != null && tech != null && !Dragging)
				screen.ZoomToTech(tech.Id);
		}

		internal void BeginDrag(QueueRow row, PointerEventData data) {
			try {
				StartDrag(row, data);
			} catch (System.Exception e) {
				// Never leave the panel stuck mid-drag
				PeterHan.PLib.Core.PUtil.LogException(e);
				CancelDrag();
			}
		}

		private void CancelDrag() {
			if (dragFrom >= 0 && dragFrom < rows.Count)
				rows[dragFrom].SetDragSource(false);
			dragFrom = -1;
			dragSlot = -1;
			if (ghost != null) {
				Destroy(ghost.gameObject);
				ghost = null;
			}
			indicator.gameObject.SetActive(false);
			ResetRowColors();
		}

		private void StartDrag(QueueRow row, PointerEventData data) {
			dragFrom = row.Index;
			dragSlot = row.Index;
			// Ghost: a copy of the row that ignores layout and raycasts
			var ghostObj = Instantiate(row.gameObject, transform, false);
			var copy = ghostObj.GetComponent<QueueRow>();
			if (copy != null)
				Destroy(copy);
			var le = ghostObj.GetComponent<LayoutElement>() ?? ghostObj.AddComponent<
				LayoutElement>();
			le.ignoreLayout = true;
			// The row already carries a CanvasGroup (QueueRow.Init), so the copy does too
			var cg = ghostObj.AddOrGet<CanvasGroup>();
			cg.alpha = 0.75f;
			cg.blocksRaycasts = false;
			ghost = ghostObj.rectTransform();
			var src = row.transform as RectTransform;
			ghost.anchorMin = ghost.anchorMax = new Vector2(0.5f, 0.5f);
			ghost.pivot = new Vector2(0.5f, 0.5f);
			ghost.sizeDelta = src.rect.size;
			row.SetDragSource(true);
			Drag(data);
		}

		internal void Drag(PointerEventData data) {
			if (!Dragging)
				return;
			var rt = transform as RectTransform;
			var cam = data.pressEventCamera;
			if (ghost != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(rt,
					data.position, cam, out Vector2 local))
				ghost.localPosition = new Vector2(0.0f, local.y);
			// Drop slot = number of rows whose centre is above the pointer
			int slot = 0;
			for (int i = 0; i < rows.Count; i++) {
				var rowRT = rows[i].transform as RectTransform;
				var centre = RectTransformUtility.WorldToScreenPoint(cam, rowRT.TransformPoint(
					rowRT.rect.center));
				if (centre.y > data.position.y)
					slot = i + 1;
			}
			dragSlot = slot;
			UpdateIndicator(slot);
			// Tint the rows that would move with the dragged one
			var techs = CurrentTechs();
			var chain = QueueReorder.GetChain(techs, dragFrom, QueueReorder.SlotToIndex(
				dragFrom, slot), PrerequisitesOf);
			for (int i = 0; i < rows.Count; i++)
				rows[i].SetColor(chain.Contains(techs[i]) ? ROW_CHAIN_COLOR : (i == 0 ?
					ROW_ACTIVE_COLOR : ROW_COLOR));
		}

		private void UpdateIndicator(int slot) {
			bool show = slot != dragFrom && slot != dragFrom + 1 && rows.Count > 1;
			indicator.gameObject.SetActive(show);
			if (show) {
				float y;
				var parentRT = rowsParent.transform as RectTransform;
				if (slot < rows.Count) {
					var r = rows[slot].transform as RectTransform;
					y = parentRT.InverseTransformPoint(r.TransformPoint(new Vector2(0.0f, r.
						rect.yMax))).y;
				} else {
					var r = rows[rows.Count - 1].transform as RectTransform;
					y = parentRT.InverseTransformPoint(r.TransformPoint(new Vector2(0.0f, r.
						rect.yMin))).y;
				}
				// Anchored to the top edge of the rows container
				indicator.anchoredPosition = new Vector2(0.0f, y - parentRT.rect.yMax);
			}
		}

		internal void EndDrag(PointerEventData data) {
			if (!Dragging)
				return;
			int from = dragFrom, slot = dragSlot;
			bool inside = RectTransformUtility.RectangleContainsScreenPoint(transform as
				RectTransform, data.position, data.pressEventCamera);
			if (from < rows.Count)
				rows[from].SetDragSource(false);
			dragFrom = -1;
			dragSlot = -1;
			if (ghost != null) {
				Destroy(ghost.gameObject);
				ghost = null;
			}
			indicator.gameObject.SetActive(false);
			ResetRowColors();
			if (inside && slot >= 0 && !dirty) {
				int to = QueueReorder.SlotToIndex(from, slot);
				if (to != from)
					// Fires ActiveResearchChanged, which rebuilds the rows
					ResearchQueuePatches.ApplyQueueOrder(QueueReorder.Move(CurrentTechs(),
						from, to, PrerequisitesOf));
			}
			if (dirty)
				Refresh();
		}

		private List<Tech> CurrentTechs() {
			var techs = new List<Tech>(rows.Count);
			foreach (var row in rows)
				techs.Add(row.Tech);
			return techs;
		}

		private static IEnumerable<Tech> PrerequisitesOf(Tech tech) {
			return tech.requiredTech;
		}

		/// <summary>
		/// Swallows drags that start on the panel background so they do not pan the tree.
		/// </summary>
		private sealed class DragSink : MonoBehaviour, IBeginDragHandler, IDragHandler,
				IEndDragHandler {
			public void OnBeginDrag(PointerEventData eventData) { }

			public void OnDrag(PointerEventData eventData) { }

			public void OnEndDrag(PointerEventData eventData) { }
		}
	}

	/// <summary>
	/// One row of the queue panel. Handles drag and click for its tech.
	/// </summary>
	internal sealed class QueueRow : MonoBehaviour, IBeginDragHandler, IDragHandler,
			IEndDragHandler, IPointerClickHandler {
		internal int Index { get; private set; }

		internal Tech Tech => inst?.tech;

		private TechInstance inst;

		private ResearchQueuePanel panel;

		private LocText nameText, numberText;

		private Image background;

		private CanvasGroup canvasGroup;

		internal void Init(ResearchQueuePanel panel, TechInstance inst, int index,
				LocText nameText, LocText numberText) {
			this.panel = panel;
			this.inst = inst;
			Index = index;
			this.nameText = nameText;
			this.numberText = numberText;
			background = GetComponent<Image>();
			canvasGroup = gameObject.AddOrGet<CanvasGroup>();
			UpdateText();
		}

		internal void SetColor(Color color) {
			if (background != null)
				background.color = color;
		}

		internal void SetDragSource(bool dragging) {
			canvasGroup.alpha = dragging ? 0.35f : 1.0f;
		}

		internal void UpdateText() {
			if (numberText != null)
				numberText.SetText((Index + 1) + ".");
			if (nameText != null && inst != null) {
				float pct = inst.GetTotalPercentageComplete();
				string name = inst.tech.Name;
				if (pct > 0.0f && !float.IsNaN(pct))
					name = string.Format(ResearchQueueStrings.ProgressFormat, name,
						GameUtil.GetFormattedPercent(pct * 100.0f));
				nameText.SetText(name);
			}
		}

		public void OnBeginDrag(PointerEventData eventData) {
			if (eventData.button == PointerEventData.InputButton.Left)
				panel.BeginDrag(this, eventData);
		}

		public void OnDrag(PointerEventData eventData) {
			panel.Drag(eventData);
		}

		public void OnEndDrag(PointerEventData eventData) {
			panel.EndDrag(eventData);
		}

		public void OnPointerClick(PointerEventData eventData) {
			if (eventData.button == PointerEventData.InputButton.Left && !eventData.dragging)
				panel.ZoomTo(Tech);
		}
	}
}
