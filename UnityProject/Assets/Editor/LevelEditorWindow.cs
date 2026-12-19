using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace HexBubble.EditorTools
{
    public class LevelEditorWindow : EditorWindow
    {
        private enum PaintTool
        {
            Brush = 0,
            Fill = 1,
            Erase = 2,
            Eyedropper = 3,
            Lock = 4,
            Unlock = 5,
            Stone = 6,
            Unstone = 7
        }

        private struct LevelSnapshot
        {
            public int width;
            public int height;
            public int shotCount;
            public int[] grid;
            public int[] lockedGrid;
            public int[] stoneGrid;
        }

        private const string LevelsDir = "Assets/Resources/Levels";
        private const int MaxUndoSteps = 50;

        private BallColorConfig colorConfig;
        private LevelJsonData currentLevel;
        private string currentFilePath = string.Empty;
        private bool isDirty;

        // 网格尺寸与视图设置
        private int gridWidth = 20;
        private int gridHeight = 20;
        private float cellSize = 26f;
        private bool showRowNumbers = true;
        private bool showColorIndex = false;
        private bool highlightFloating = true;

        // 工具与画笔状态
        private PaintTool currentTool = PaintTool.Brush;
        private int selectedColorIndex = 0;
        private int brushRadius = 1; // 1 = 单格, 2 = 7格, 3 = 19格
        private bool mirrorX = false;

        // 随机关卡生成参数
        private bool showGeneratorPanel = false;
        private int genFillRows = 12;
        private float genDensity = 0.92f;
        private int genTargetClusterSize = 8;
        private int genMinClusterSize = 3;
        private int genSmoothPasses = 2;
        private int genColorMask = -1; // bitmask of allowed colors (-1 = 全部)

        // 快速关卡列表
        private string[] availableLevelPaths = Array.Empty<string>();
        private string[] availableLevelNames = Array.Empty<string>();
        private int selectedLevelListIndex = -1;

        // 撤销 / 重做栈
        private readonly List<LevelSnapshot> undoStack = new List<LevelSnapshot>();
        private readonly List<LevelSnapshot> redoStack = new List<LevelSnapshot>();
        private bool isDraggingStroke;
        private bool strokeSnapshotSaved;

        // 悬空球校验缓存
        private readonly HashSet<GridPosition> floatingCells = new HashSet<GridPosition>();
        private readonly Dictionary<int, int> colorCounts = new Dictionary<int, int>();
        private int totalBallCount;
        private int estimatedShotCount;
        private int estimatedClusterCount;
        private bool statsDirty = true;

        // 复用缓冲区，避免 OnGUI 频繁 GC
        private readonly List<GridPosition> neighborBuffer = new List<GridPosition>(6);
        private readonly List<GridPosition> brushPreviewCells = new List<GridPosition>(32);
        private readonly HashSet<GridPosition> visitedSet = new HashSet<GridPosition>();
        private readonly Queue<GridPosition> bfsQueue = new Queue<GridPosition>();

        private Vector2 scrollPos;
        private Vector2 leftPanelScroll;
        private GridPosition hoveredCell = new GridPosition(-1, -1);

        [MenuItem("Tools/HexBubble/关卡编辑器 (Level Editor)")]
        public static void ShowWindow()
        {
            var win = GetWindow<LevelEditorWindow>("关卡编辑器");
            win.minSize = new Vector2(820f, 560f);
        }

        private void OnEnable()
        {
            wantsMouseMove = true;
            AutoFindColorConfig();
            RefreshLevelList();

            if (currentLevel == null)
                CreateNewLevel();
        }

        private void AutoFindColorConfig()
        {
            if (colorConfig != null)
                return;

            string[] guids = AssetDatabase.FindAssets("t:BallColorConfig");
            if (guids != null && guids.Length > 0)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[0]);
                colorConfig = AssetDatabase.LoadAssetAtPath<BallColorConfig>(path);
            }
        }

        private void RefreshLevelList()
        {
            if (!Directory.Exists(LevelsDir))
            {
                availableLevelPaths = Array.Empty<string>();
                availableLevelNames = Array.Empty<string>();
                selectedLevelListIndex = -1;
                return;
            }

            string[] files = Directory.GetFiles(LevelsDir, "*.json", SearchOption.TopDirectoryOnly);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);

            availableLevelPaths = files;
            availableLevelNames = new string[files.Length];
            selectedLevelListIndex = -1;

            string currentNorm = string.IsNullOrEmpty(currentFilePath)
                ? string.Empty
                : Path.GetFullPath(currentFilePath);

            for (int i = 0; i < files.Length; i++)
            {
                availableLevelNames[i] = Path.GetFileNameWithoutExtension(files[i]);
                if (!string.IsNullOrEmpty(currentNorm) &&
                    string.Equals(Path.GetFullPath(files[i]), currentNorm, StringComparison.OrdinalIgnoreCase))
                {
                    selectedLevelListIndex = i;
                }
            }
        }

        private void OnGUI()
        {
            HandleShortcuts();
            DrawTopToolbar();

            if (colorConfig == null)
            {
                colorConfig = (BallColorConfig)EditorGUILayout.ObjectField(
                    "颜色配置 (必填)", colorConfig, typeof(BallColorConfig), false);
                EditorGUILayout.HelpBox(
                    "请先创建并指定一个 BallColorConfig 资产（例如 Assets/Config/DefaultColors.asset）。",
                    MessageType.Warning);
                return;
            }

            if (statsDirty)
                RecalculateStatsAndFloating();

            EditorGUILayout.BeginHorizontal();
            {
                DrawLeftControlPanel();
                DrawCanvasArea();
            }
            EditorGUILayout.EndHorizontal();

            DrawStatusBar();
        }

        private void HandleShortcuts()
        {
            Event e = Event.current;
            if (e == null || e.type != EventType.KeyDown)
                return;

            bool ctrlOrCmd = e.control || e.command;

            if (ctrlOrCmd && e.keyCode == KeyCode.Z)
            {
                if (e.shift) Redo();
                else Undo();
                e.Use();
            }
            else if (ctrlOrCmd && e.keyCode == KeyCode.Y)
            {
                Redo();
                e.Use();
            }
            else if (ctrlOrCmd && e.keyCode == KeyCode.S)
            {
                SaveCurrentOrSaveAs();
                e.Use();
            }
            else if (!ctrlOrCmd)
            {
                switch (e.keyCode)
                {
                    case KeyCode.B: currentTool = PaintTool.Brush; Repaint(); e.Use(); break;
                    case KeyCode.G: currentTool = PaintTool.Fill; Repaint(); e.Use(); break;
                    case KeyCode.E: currentTool = PaintTool.Erase; Repaint(); e.Use(); break;
                    case KeyCode.I: currentTool = PaintTool.Eyedropper; Repaint(); e.Use(); break;
                    case KeyCode.M: mirrorX = !mirrorX; Repaint(); e.Use(); break;
                }
            }
        }

        private void DrawTopToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            {
                if (GUILayout.Button("新建", EditorStyles.toolbarButton, GUILayout.Width(48)))
                    CreateNewLevel();

                if (GUILayout.Button("保存", EditorStyles.toolbarButton, GUILayout.Width(48)))
                    SaveCurrentOrSaveAs();

                if (GUILayout.Button("另存为...", EditorStyles.toolbarButton, GUILayout.Width(64)))
                    SaveAsJson();

                if (GUILayout.Button("打开 JSON", EditorStyles.toolbarButton, GUILayout.Width(72)))
                    LoadFromJsonDialog();

                GUILayout.Space(8);

                // 快速切换 Resources/Levels 下已有 JSON
                GUILayout.Label("快速加载:", EditorStyles.miniLabel, GUILayout.Width(54));
                EditorGUI.BeginChangeCheck();
                int nextIdx = EditorGUILayout.Popup(
                    selectedLevelListIndex, availableLevelNames, EditorStyles.toolbarPopup, GUILayout.Width(130));
                if (EditorGUI.EndChangeCheck() && nextIdx >= 0 && nextIdx < availableLevelPaths.Length)
                {
                    LoadLevelFromPath(availableLevelPaths[nextIdx]);
                }

                if (GUILayout.Button("刷新", EditorStyles.toolbarButton, GUILayout.Width(42)))
                    RefreshLevelList();

                GUILayout.FlexibleSpace();

                GUI.enabled = undoStack.Count > 0;
                if (GUILayout.Button($"撤销 ({undoStack.Count})", EditorStyles.toolbarButton, GUILayout.Width(68)))
                    Undo();

                GUI.enabled = redoStack.Count > 0;
                if (GUILayout.Button($"重做 ({redoStack.Count})", EditorStyles.toolbarButton, GUILayout.Width(68)))
                    Redo();
                GUI.enabled = true;

                GUILayout.Space(6);

                if (GUILayout.Button("应用到场景并运行", EditorStyles.toolbarButton, GUILayout.Width(118)))
                    SaveAndPlayInScene();
            }
            EditorGUILayout.EndHorizontal();
        }

        private void DrawLeftControlPanel()
        {
            leftPanelScroll = EditorGUILayout.BeginScrollView(
                leftPanelScroll, GUILayout.Width(280f));

            // 1. 颜色配置与弹药覆盖
            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.LabelField("基础配置", EditorStyles.boldLabel);
            colorConfig = (BallColorConfig)EditorGUILayout.ObjectField(
                "颜色配置", colorConfig, typeof(BallColorConfig), false);

            if (currentLevel != null)
            {
                EditorGUI.BeginChangeCheck();
                int nextShots = Mathf.Max(0, EditorGUILayout.IntField("发射球数 (0=自动)", currentLevel.shotCount));
                if (EditorGUI.EndChangeCheck())
                {
                    PushUndoSnapshot();
                    currentLevel.shotCount = nextShots;
                    MarkDirty();
                }
            }
            EditorGUILayout.EndVertical();

            // 2. 工具 & 调色板
            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.LabelField("绘制工具 (B/G/E/I, Alt吸管)", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            DrawToolButton(PaintTool.Brush, "画笔 (B)");
            DrawToolButton(PaintTool.Fill, "填充 (G)");
            DrawToolButton(PaintTool.Erase, "擦除 (E)");
            DrawToolButton(PaintTool.Eyedropper, "吸管 (I)");
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            DrawToolButton(PaintTool.Lock, "加锁障碍");
            DrawToolButton(PaintTool.Unlock, "移除锁链");
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            DrawToolButton(PaintTool.Stone, "石头障碍");
            DrawToolButton(PaintTool.Unstone, "移除石头");
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4);
            brushRadius = Mathf.Max(1, EditorGUILayout.IntField("画笔半径", brushRadius));
            mirrorX = EditorGUILayout.Toggle("水平对称绘制 (M)", mirrorX);

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("调色板 (左键画 / 右键擦)", EditorStyles.miniBoldLabel);
            DrawPaletteGrid();
            EditorGUILayout.EndVertical();

            // 3. 尺寸与显示
            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.LabelField("网格尺寸与显示", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            int nextWidth = Mathf.Max(1, EditorGUILayout.DelayedIntField("宽度 (列)", gridWidth));
            int nextHeight = Mathf.Max(1, EditorGUILayout.DelayedIntField("高度 (行)", gridHeight));
            if (EditorGUI.EndChangeCheck())
            {
                gridWidth = nextWidth;
                gridHeight = nextHeight;
                ResizeLevelPreserveContent(gridWidth, gridHeight);
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("应用尺寸 (保留原有球)"))
                ResizeLevelPreserveContent(gridWidth, gridHeight);
            if (GUILayout.Button("重置尺寸清空"))
                CreateNewLevel();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4);
            cellSize = Mathf.Max(4f, EditorGUILayout.FloatField("格子大小", cellSize));
            showRowNumbers = EditorGUILayout.Toggle("显示行号", showRowNumbers);
            showColorIndex = EditorGUILayout.Toggle("显示颜色索引", showColorIndex);
            highlightFloating = EditorGUILayout.Toggle("高亮悬空球警告", highlightFloating);
            EditorGUILayout.EndVertical();

            // 4. 整盘变换与清理
            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.LabelField("整盘操作", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("上移")) ShiftGrid(0, -1);
            if (GUILayout.Button("下移")) ShiftGrid(0, 1);
            if (GUILayout.Button("左移")) ShiftGrid(-1, 0);
            if (GUILayout.Button("右移")) ShiftGrid(1, 0);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("水平镜像翻转")) FlipHorizontal();
            if (GUILayout.Button("清除悬空球")) RemoveFloatingBalls();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("填满当前色")) FillAll(selectedColorIndex);
            if (GUILayout.Button("清空全部")) FillAll(-1);
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();

            // 5. 随机 / 聚类关卡生成器
            EditorGUILayout.BeginVertical("box");
            showGeneratorPanel = EditorGUILayout.Foldout(showGeneratorPanel, "随机关卡生成器", true, EditorStyles.boldLabel);
            if (showGeneratorPanel)
            {
                genFillRows = Mathf.Max(1, EditorGUILayout.IntField("生成行数", genFillRows));
                genDensity = EditorGUILayout.Slider("填充密度", genDensity, 0.2f, 1f);
                genTargetClusterSize = Mathf.Max(1, EditorGUILayout.IntField("目标同色块大小", genTargetClusterSize));
                genMinClusterSize = Mathf.Max(1, EditorGUILayout.IntField("最小连片球数", genMinClusterSize));
                genSmoothPasses = EditorGUILayout.IntSlider("杂色平滑次数", genSmoothPasses, 0, 4);

                EditorGUILayout.LabelField("参与生成颜色:", EditorStyles.miniLabel);
                DrawGeneratorColorMask();

                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("生成随机球阵"))
                    GenerateRandomLevel(false);
                if (GUILayout.Button("生成对称球阵"))
                    GenerateRandomLevel(true);
                EditorGUILayout.EndHorizontal();

                if (GUILayout.Button("清理当前关卡杂色孤球"))
                    CleanStrayColorsInCurrentLevel();
            }
            EditorGUILayout.EndVertical();

            // 6. 实时统计
            DrawStatsPanel();

            EditorGUILayout.EndScrollView();
        }

        private void DrawToolButton(PaintTool tool, string label)
        {
            Color prev = GUI.backgroundColor;
            if (currentTool == tool)
                GUI.backgroundColor = new Color(0.45f, 0.82f, 1f);

            if (GUILayout.Button(label, GUILayout.Height(24)))
                currentTool = tool;

            GUI.backgroundColor = prev;
        }

        private void DrawPaletteGrid()
        {
            int count = colorConfig.colors.Count;
            if (count == 0)
            {
                EditorGUILayout.HelpBox("BallColorConfig 中还没有配置颜色。", MessageType.Info);
                return;
            }

            selectedColorIndex = Mathf.Clamp(selectedColorIndex, 0, count - 1);

            const int cols = 5;
            for (int i = 0; i < count; i += cols)
            {
                EditorGUILayout.BeginHorizontal();
                for (int j = 0; j < cols && i + j < count; j++)
                {
                    int idx = i + j;
                    Color col = GetColorEntryColor(idx);
                    bool isSelected = selectedColorIndex == idx && currentTool != PaintTool.Erase;

                    Color prevBg = GUI.backgroundColor;
                    GUI.backgroundColor = col;

                    string title = isSelected ? $"●{idx}" : idx.ToString();
                    if (GUILayout.Button(title, GUILayout.Width(46), GUILayout.Height(30)))
                    {
                        selectedColorIndex = idx;
                        if (currentTool == PaintTool.Erase || currentTool == PaintTool.Eyedropper)
                            currentTool = PaintTool.Brush;
                    }
                    GUI.backgroundColor = prevBg;
                }
                EditorGUILayout.EndHorizontal();
            }

            string colorName = colorConfig.colors[selectedColorIndex].colorName;
            string displayName = string.IsNullOrEmpty(colorName) ? $"颜色 #{selectedColorIndex}" : $"{colorName} (#{selectedColorIndex})";
            EditorGUILayout.LabelField($"当前选中: {displayName}", EditorStyles.miniLabel);
        }

        private void DrawGeneratorColorMask()
        {
            int count = colorConfig.colors.Count;
            EditorGUILayout.BeginHorizontal();
            for (int i = 0; i < count; i++)
            {
                bool enabled = (genColorMask & (1 << i)) != 0;
                Color prev = GUI.backgroundColor;
                GUI.backgroundColor = enabled ? GetColorEntryColor(i) : new Color(0.35f, 0.35f, 0.35f);

                if (GUILayout.Toggle(enabled, i.ToString(), "Button", GUILayout.Width(28), GUILayout.Height(22)) != enabled)
                {
                    if (enabled) genColorMask &= ~(1 << i);
                    else genColorMask |= (1 << i);
                }
                GUI.backgroundColor = prev;
            }
            EditorGUILayout.EndHorizontal();
        }

        private void DrawStatsPanel()
        {
            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.LabelField("关卡统计与校验", EditorStyles.boldLabel);
            int curW = currentLevel != null ? currentLevel.width : 0;
            int curH = currentLevel != null ? currentLevel.height : 0;
            int totalCells = curW * curH;
            EditorGUILayout.LabelField($"画布尺寸: {curW} 列 × {curH} 行（总格数 {totalCells}）");
            EditorGUILayout.LabelField($"已放球数: {totalBallCount}（空位 {Mathf.Max(0, totalCells - totalBallCount)}）");

            string shotInfo = (currentLevel != null && currentLevel.shotCount > 0)
                ? $"发射球数: {currentLevel.shotCount} 发（手动指定，建议 {estimatedShotCount} 发 / {estimatedClusterCount} 簇）"
                : $"发射球数: 自动匹配 {estimatedShotCount} 发（基于 {estimatedClusterCount} 个同色簇）";
            EditorGUILayout.LabelField(shotInfo, EditorStyles.miniLabel);

            if (floatingCells.Count > 0)
            {
                EditorGUILayout.HelpBox(
                    $"检测到 {floatingCells.Count} 个未与第 0 行相连的悬空球（进入游戏后开局不会受支撑，将在首次消除检查时掉落）。",
                    MessageType.Warning);
            }
            else if (totalBallCount > 0)
            {
                EditorGUILayout.LabelField("支撑校验: 全部球均与第 0 行连通 ✓", EditorStyles.miniLabel);
            }

            if (totalBallCount > 0)
            {
                for (int i = 0; i < colorConfig.colors.Count; i++)
                {
                    colorCounts.TryGetValue(i, out int c);
                    if (c <= 0) continue;

                    float ratio = (float)c / totalBallCount;
                    Rect barRect = GUILayoutUtility.GetRect(10f, 16f, GUILayout.ExpandWidth(true));
                    EditorGUI.DrawRect(barRect, new Color(0.16f, 0.16f, 0.16f));

                    Rect fillRect = new Rect(barRect.x, barRect.y, barRect.width * ratio, barRect.height);
                    Color col = GetColorEntryColor(i);
                    col.a = 0.85f;
                    EditorGUI.DrawRect(fillRect, col);

                    GUI.Label(barRect, $"  色 {i}: {c} ({ratio * 100f:0.0}%)", EditorStyles.whiteMiniLabel);
                }
            }
            EditorGUILayout.EndVertical();
        }

        private void DrawCanvasArea()
        {
            EditorGUILayout.BeginVertical();
            scrollPos = EditorGUILayout.BeginScrollView(scrollPos, "box");
            DrawHexGridCanvas();
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        private void DrawHexGridCanvas()
        {
            if (currentLevel == null)
                return;

            float rowNumMargin = showRowNumbers ? 34f : 6f;
            float hexRowHeight = cellSize * 0.88f;
            float totalW = rowNumMargin + (currentLevel.width + 0.5f) * cellSize + 12f;
            float totalH = currentLevel.height * hexRowHeight + cellSize * 0.35f + 12f;

            Rect canvasRect = GUILayoutUtility.GetRect(totalW, totalH);
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(canvasRect, new Color(0.11f, 0.12f, 0.14f));

            Event e = Event.current;
            GridPosition newHovered = new GridPosition(-1, -1);

            float ballRadius = cellSize * 0.44f;
            float gridStartX = canvasRect.x + rowNumMargin;
            float gridStartY = canvasRect.y + 8f;

            // 先定位鼠标命中的六角格
            Vector2 mousePos = e.mousePosition;
            if (canvasRect.Contains(mousePos))
            {
                float bestDistSqr = (cellSize * 0.52f) * (cellSize * 0.52f);
                for (int y = 0; y < currentLevel.height; y++)
                {
                    float cy = gridStartY + y * hexRowHeight + cellSize * 0.5f;
                    if (Mathf.Abs(mousePos.y - cy) > cellSize * 0.65f)
                        continue;

                    float xOffset = (y % 2 != 0) ? cellSize * 0.5f : 0f;
                    for (int x = 0; x < currentLevel.width; x++)
                    {
                        float cx = gridStartX + x * cellSize + xOffset + cellSize * 0.5f;
                        float dx = mousePos.x - cx;
                        float dy = mousePos.y - cy;
                        float d2 = dx * dx + dy * dy;
                        if (d2 < bestDistSqr)
                        {
                            bestDistSqr = d2;
                            newHovered = new GridPosition(y, x);
                        }
                    }
                }
            }

            if (newHovered != hoveredCell)
            {
                hoveredCell = newHovered;
                if (e.type == EventType.MouseMove)
                    Repaint();
            }

            // 计算画笔预览格（供绘制高亮与鼠标交互）
            brushPreviewCells.Clear();
            if (hoveredCell.Row >= 0)
                CollectBrushCells(hoveredCell, brushPreviewCells);

            // 绘制对称中线提示
            if (mirrorX && e.type == EventType.Repaint)
            {
                float midX = gridStartX + (currentLevel.width * 0.5f + 0.25f) * cellSize;
                EditorGUI.DrawRect(new Rect(midX - 0.5f, gridStartY, 1.5f, currentLevel.height * hexRowHeight),
                    new Color(0.35f, 0.85f, 1f, 0.35f));
            }

            // 仅在 Repaint 时绘制六角网格圆球
            if (e.type == EventType.Repaint)
            {
                Color prevHandleColor = Handles.color;
                Handles.BeginGUI();

                for (int y = 0; y < currentLevel.height; y++)
                {
                    float cy = gridStartY + y * hexRowHeight + cellSize * 0.5f;
                    float xOffset = (y % 2 != 0) ? cellSize * 0.5f : 0f;

                    if (showRowNumbers)
                    {
                        GUI.Label(
                            new Rect(canvasRect.x + 4f, cy - 8f, 28f, 16f),
                            y.ToString(),
                            EditorStyles.centeredGreyMiniLabel);
                    }

                    for (int x = 0; x < currentLevel.width; x++)
                    {
                        float cx = gridStartX + x * cellSize + xOffset + cellSize * 0.5f;
                        Vector3 center = new Vector3(cx, cy, 0f);
                        int colorIndex = currentLevel.GetCell(x, y);

                        if (colorIndex < 0)
                        {
                            Handles.color = new Color(0.22f, 0.24f, 0.27f, 0.7f);
                            Handles.DrawSolidDisc(center, Vector3.forward, ballRadius * 0.58f);
                            Handles.color = new Color(0.32f, 0.35f, 0.40f, 0.4f);
                            Handles.DrawWireDisc(center, Vector3.forward, ballRadius * 0.92f);
                        }
                        else
                        {
                            Color ballColor = GetColorEntryColor(colorIndex);
                            Handles.color = ballColor;
                            Handles.DrawSolidDisc(center, Vector3.forward, ballRadius);

                            // 高光点增加球体感
                            Handles.color = new Color(1f, 1f, 1f, 0.28f);
                            Handles.DrawSolidDisc(
                                center + new Vector3(-ballRadius * 0.28f, -ballRadius * 0.28f, 0f),
                                Vector3.forward,
                                ballRadius * 0.26f);

                            // 石头球障碍视觉标记（哑光岩石球体 + 深色裂纹）
                            if (currentLevel.IsCellStone(x, y))
                            {
                                Handles.color = new Color(0.56f, 0.54f, 0.50f, 1f);
                                Handles.DrawSolidDisc(center, Vector3.forward, ballRadius);
                                Handles.color = new Color(0.24f, 0.21f, 0.19f, 0.95f);
                                Handles.DrawWireDisc(center, Vector3.forward, ballRadius);
                                float rc = ballRadius * 0.62f;
                                Handles.DrawAAPolyLine(2.5f,
                                    center + new Vector3(-rc * 0.4f, -rc, 0f),
                                    center + new Vector3(0f, -rc * 0.1f, 0f),
                                    center + new Vector3(rc * 0.7f, -rc * 0.35f, 0f));
                                Handles.DrawAAPolyLine(2.5f,
                                    center + new Vector3(0f, -rc * 0.1f, 0f),
                                    center + new Vector3(-rc * 0.3f, rc * 0.75f, 0f));
                            }
                            // 锁链障碍视觉标记（深铁色交叉锁带 + 金色锁芯）
                            else if (currentLevel.IsCellLocked(x, y))
                            {
                                float rLock = ballRadius * 0.78f;
                                Handles.color = new Color(0.16f, 0.18f, 0.22f, 0.95f);
                                Handles.DrawAAPolyLine(3f,
                                    center + new Vector3(-rLock, -rLock, 0f),
                                    center + new Vector3(rLock, rLock, 0f));
                                Handles.DrawAAPolyLine(3f,
                                    center + new Vector3(-rLock, rLock, 0f),
                                    center + new Vector3(rLock, -rLock, 0f));
                                Handles.color = new Color(1f, 0.84f, 0.22f, 1f);
                                Handles.DrawSolidDisc(center, Vector3.forward, ballRadius * 0.34f);
                            }

                            // 悬空球红框警告
                            if (highlightFloating && floatingCells.Contains(new GridPosition(y, x)))
                            {
                                Handles.color = new Color(1f, 0.22f, 0.22f, 0.95f);
                                Handles.DrawWireDisc(center, Vector3.forward, ballRadius + 1.5f);
                                Handles.DrawWireDisc(center, Vector3.forward, ballRadius + 2.5f);
                            }

                            if (showColorIndex && cellSize >= 18f)
                            {
                                GUI.Label(
                                    new Rect(cx - 10f, cy - 8f, 20f, 16f),
                                    colorIndex.ToString(),
                                    EditorStyles.whiteMiniLabel);
                            }
                        }
                    }
                }

                // 绘制当前悬停画笔预览框
                if (brushPreviewCells.Count > 0)
                {
                    Handles.color = currentTool == PaintTool.Erase
                        ? new Color(1f, 0.4f, 0.4f, 0.9f)
                        : new Color(1f, 1f, 1f, 0.9f);

                    for (int i = 0; i < brushPreviewCells.Count; i++)
                    {
                        GridPosition gp = brushPreviewCells[i];
                        float cy = gridStartY + gp.Row * hexRowHeight + cellSize * 0.5f;
                        float xOffset = (gp.Row % 2 != 0) ? cellSize * 0.5f : 0f;
                        float cx = gridStartX + gp.Col * cellSize + xOffset + cellSize * 0.5f;
                        Handles.DrawWireDisc(new Vector3(cx, cy, 0f), Vector3.forward, ballRadius + 2f);
                    }
                }

                Handles.EndGUI();
                Handles.color = prevHandleColor;
            }

            // 处理鼠标交互
            HandleCanvasMouse(e);
        }

        private void HandleCanvasMouse(Event e)
        {
            if (e.type == EventType.MouseUp)
            {
                isDraggingStroke = false;
                strokeSnapshotSaved = false;
                return;
            }

            if (hoveredCell.Row < 0)
                return;

            if (e.type != EventType.MouseDown && e.type != EventType.MouseDrag)
                return;

            if (e.button != 0 && e.button != 1)
                return;

            // Alt + 左键快捷吸管
            if (e.button == 0 && e.alt && e.type == EventType.MouseDown)
            {
                PickColorAt(hoveredCell);
                e.Use();
                return;
            }

            // 右键一律作为擦除
            if (e.button == 1)
            {
                if (e.type == EventType.MouseDown)
                {
                    isDraggingStroke = true;
                    strokeSnapshotSaved = false;
                }

                if (isDraggingStroke)
                    ApplyBrushAt(hoveredCell, -1);

                e.Use();
                return;
            }

            // 左键按当前工具执行
            if (e.type == EventType.MouseDown)
            {
                if (currentTool == PaintTool.Eyedropper)
                {
                    PickColorAt(hoveredCell);
                    e.Use();
                    return;
                }

                if (currentTool == PaintTool.Fill)
                {
                    FloodFillAt(hoveredCell, selectedColorIndex);
                    e.Use();
                    return;
                }

                isDraggingStroke = true;
                strokeSnapshotSaved = false;
            }

            if (isDraggingStroke && (currentTool == PaintTool.Brush || currentTool == PaintTool.Erase))
            {
                int value = currentTool == PaintTool.Erase ? -1 : selectedColorIndex;
                ApplyBrushAt(hoveredCell, value);
                e.Use();
            }
            else if (isDraggingStroke && (currentTool == PaintTool.Lock || currentTool == PaintTool.Unlock))
            {
                ApplyLockBrushAt(hoveredCell, currentTool == PaintTool.Lock);
                e.Use();
            }
            else if (isDraggingStroke && (currentTool == PaintTool.Stone || currentTool == PaintTool.Unstone))
            {
                ApplyStoneBrushAt(hoveredCell, currentTool == PaintTool.Stone);
                e.Use();
            }
        }

        private void PickColorAt(GridPosition pos)
        {
            int c = currentLevel.GetCell(pos.Col, pos.Row);
            if (c >= 0 && c < colorConfig.colors.Count)
            {
                selectedColorIndex = c;
                currentTool = PaintTool.Brush;
                Repaint();
            }
        }

        private void CollectBrushCells(GridPosition center, List<GridPosition> results)
        {
            results.Clear();
            AddHexDisk(center, brushRadius - 1, results);

            if (mirrorX)
            {
                GridPosition mirrored = new GridPosition(center.Row, currentLevel.width - 1 - center.Col);
                AddHexDisk(mirrored, brushRadius - 1, results);
            }
        }

        private void AddHexDisk(GridPosition center, int hexRadius, List<GridPosition> results)
        {
            if (center.Row < 0 || center.Row >= currentLevel.height ||
                center.Col < 0 || center.Col >= currentLevel.width)
            {
                return;
            }

            visitedSet.Clear();
            bfsQueue.Clear();

            visitedSet.Add(center);
            bfsQueue.Enqueue(center);

            int depth = 0;
            while (bfsQueue.Count > 0)
            {
                int levelCount = bfsQueue.Count;
                for (int i = 0; i < levelCount; i++)
                {
                    GridPosition cur = bfsQueue.Dequeue();
                    if (!results.Contains(cur))
                        results.Add(cur);

                    if (depth >= hexRadius)
                        continue;

                    HexGridNeighbor.GetNeighbors(cur, neighborBuffer);
                    for (int n = 0; n < neighborBuffer.Count; n++)
                    {
                        GridPosition next = neighborBuffer[n];
                        if (next.Row < 0 || next.Row >= currentLevel.height ||
                            next.Col < 0 || next.Col >= currentLevel.width)
                        {
                            continue;
                        }

                        if (visitedSet.Add(next))
                            bfsQueue.Enqueue(next);
                    }
                }
                depth++;
            }
        }

        private void ApplyBrushAt(GridPosition center, int colorValue)
        {
            CollectBrushCells(center, brushPreviewCells);

            bool anyChanged = false;
            for (int i = 0; i < brushPreviewCells.Count; i++)
            {
                GridPosition p = brushPreviewCells[i];
                if (currentLevel.GetCell(p.Col, p.Row) != colorValue)
                {
                    if (!strokeSnapshotSaved)
                    {
                        PushUndoSnapshot();
                        strokeSnapshotSaved = true;
                    }

                    SetCell(p.Col, p.Row, colorValue);
                    if (colorValue < 0 && currentLevel.IsCellLocked(p.Col, p.Row))
                        currentLevel.SetCellLocked(p.Col, p.Row, false);
                    if (colorValue < 0 && currentLevel.IsCellStone(p.Col, p.Row))
                        currentLevel.SetCellStone(p.Col, p.Row, false);
                    anyChanged = true;
                }
            }

            if (anyChanged)
            {
                MarkDirty();
                Repaint();
            }
        }

        private void ApplyLockBrushAt(GridPosition center, bool locked)
        {
            CollectBrushCells(center, brushPreviewCells);

            bool anyChanged = false;
            for (int i = 0; i < brushPreviewCells.Count; i++)
            {
                GridPosition p = brushPreviewCells[i];
                if (currentLevel.GetCell(p.Col, p.Row) < 0)
                    continue;

                if (currentLevel.IsCellLocked(p.Col, p.Row) != locked)
                {
                    if (!strokeSnapshotSaved)
                    {
                        PushUndoSnapshot();
                        strokeSnapshotSaved = true;
                    }

                    currentLevel.SetCellLocked(p.Col, p.Row, locked);
                    if (locked && currentLevel.IsCellStone(p.Col, p.Row))
                        currentLevel.SetCellStone(p.Col, p.Row, false);
                    anyChanged = true;
                }
            }

            if (anyChanged)
            {
                MarkDirty();
                Repaint();
            }
        }

        private void ApplyStoneBrushAt(GridPosition center, bool stone)
        {
            CollectBrushCells(center, brushPreviewCells);

            bool anyChanged = false;
            for (int i = 0; i < brushPreviewCells.Count; i++)
            {
                GridPosition p = brushPreviewCells[i];
                if (currentLevel.GetCell(p.Col, p.Row) < 0)
                    continue;

                if (currentLevel.IsCellStone(p.Col, p.Row) != stone)
                {
                    if (!strokeSnapshotSaved)
                    {
                        PushUndoSnapshot();
                        strokeSnapshotSaved = true;
                    }

                    currentLevel.SetCellStone(p.Col, p.Row, stone);
                    if (stone && currentLevel.IsCellLocked(p.Col, p.Row))
                        currentLevel.SetCellLocked(p.Col, p.Row, false);
                    anyChanged = true;
                }
            }

            if (anyChanged)
            {
                MarkDirty();
                Repaint();
            }
        }

        private void FloodFillAt(GridPosition start, int targetValue)
        {
            int original = currentLevel.GetCell(start.Col, start.Row);
            if (original == targetValue)
                return;

            PushUndoSnapshot();

            FloodFillSingle(start, original, targetValue);

            if (mirrorX)
            {
                GridPosition mirrored = new GridPosition(start.Row, currentLevel.width - 1 - start.Col);
                if (currentLevel.GetCell(mirrored.Col, mirrored.Row) == original)
                    FloodFillSingle(mirrored, original, targetValue);
            }

            MarkDirty();
            Repaint();
        }

        private void FloodFillSingle(GridPosition start, int matchValue, int newValue)
        {
            visitedSet.Clear();
            bfsQueue.Clear();

            visitedSet.Add(start);
            bfsQueue.Enqueue(start);

            while (bfsQueue.Count > 0)
            {
                GridPosition cur = bfsQueue.Dequeue();
                if (currentLevel.GetCell(cur.Col, cur.Row) != matchValue)
                    continue;

                SetCell(cur.Col, cur.Row, newValue);

                HexGridNeighbor.GetNeighbors(cur, neighborBuffer);
                for (int i = 0; i < neighborBuffer.Count; i++)
                {
                    GridPosition next = neighborBuffer[i];
                    if (next.Row < 0 || next.Row >= currentLevel.height ||
                        next.Col < 0 || next.Col >= currentLevel.width)
                    {
                        continue;
                    }

                    if (visitedSet.Add(next) && currentLevel.GetCell(next.Col, next.Row) == matchValue)
                        bfsQueue.Enqueue(next);
                }
            }
        }

        private void ResizeLevelPreserveContent(int newW, int newH)
        {
            if (currentLevel == null)
            {
                CreateNewLevel();
                return;
            }

            if (newW == currentLevel.width && newH == currentLevel.height)
                return;

            PushUndoSnapshot();

            var newGrid = new List<int>(newW * newH);
            for (int y = 0; y < newH; y++)
            {
                for (int x = 0; x < newW; x++)
                {
                    int val = (x < currentLevel.width && y < currentLevel.height)
                        ? currentLevel.GetCell(x, y)
                        : -1;
                    newGrid.Add(val);
                }
            }

            currentLevel.width = newW;
            currentLevel.height = newH;
            currentLevel.grid = newGrid;

            MarkDirty();
            Repaint();
        }

        private void ShiftGrid(int dx, int dy)
        {
            if (currentLevel == null)
                return;

            PushUndoSnapshot();

            int w = currentLevel.width;
            int h = currentLevel.height;
            var shifted = new List<int>(w * h);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int srcX = x - dx;
                    int srcY = y - dy;
                    int val = (srcX >= 0 && srcX < w && srcY >= 0 && srcY < h)
                        ? currentLevel.GetCell(srcX, srcY)
                        : -1;
                    shifted.Add(val);
                }
            }

            currentLevel.grid = shifted;
            MarkDirty();
            Repaint();
        }

        private void FlipHorizontal()
        {
            if (currentLevel == null)
                return;

            PushUndoSnapshot();

            int w = currentLevel.width;
            int h = currentLevel.height;
            var flipped = new List<int>(w * h);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                    flipped.Add(currentLevel.GetCell(w - 1 - x, y));
            }

            currentLevel.grid = flipped;
            MarkDirty();
            Repaint();
        }

        private void FillAll(int value)
        {
            if (currentLevel == null)
                return;

            PushUndoSnapshot();

            for (int i = 0; i < currentLevel.grid.Count; i++)
                currentLevel.grid[i] = value;

            MarkDirty();
            Repaint();
        }

        private void RemoveFloatingBalls()
        {
            RecalculateStatsAndFloating();
            if (floatingCells.Count == 0)
                return;

            PushUndoSnapshot();
            foreach (GridPosition pos in floatingCells)
                SetCell(pos.Col, pos.Row, -1);

            MarkDirty();
            Repaint();
        }

        private void GenerateRandomLevel(bool symmetric)
        {
            if (currentLevel == null || colorConfig == null || colorConfig.colors.Count == 0)
                return;

            var allowedColors = new List<int>();
            for (int i = 0; i < colorConfig.colors.Count; i++)
            {
                if ((genColorMask & (1 << i)) != 0)
                    allowedColors.Add(i);
            }

            if (allowedColors.Count == 0)
            {
                EditorUtility.DisplayDialog("提示", "请至少勾选一种参与生成的颜色！", "确定");
                return;
            }

            PushUndoSnapshot();

            int w = currentLevel.width;
            int h = currentLevel.height;
            int fillRows = Mathf.Clamp(genFillRows, 1, h);

            for (int i = 0; i < currentLevel.grid.Count; i++)
                currentLevel.grid[i] = -1;

            int maxCol = symmetric ? (w + 1) / 2 : w;

            // 1. 先确定占用形状（第 0 行优先保留顶锚，再按密度填充）
            for (int y = 0; y < fillRows; y++)
            {
                for (int x = 0; x < maxCol; x++)
                {
                    bool occupied = (y == 0 && genDensity >= 0.4f) || UnityEngine.Random.value <= genDensity;
                    if (!occupied)
                        continue;

                    int placeholderColor = allowedColors[0];
                    SetCell(x, y, placeholderColor);
                    if (symmetric)
                        SetCell(w - 1 - x, y, placeholderColor);
                }
            }

            // 裁剪掉与顶部断联的悬空区域（全对称裁剪不会破坏对称性）
            PruneDisconnectedOccupiedCells(fillRows, w);

            // 2. 收集有效生成区域（对称时只在左半区生长色块，确保同色块完整再镜像）
            var activeCells = new List<GridPosition>();
            for (int y = 0; y < fillRows; y++)
            {
                for (int x = 0; x < maxCol; x++)
                {
                    if (currentLevel.GetCell(x, y) >= 0)
                        activeCells.Add(new GridPosition(y, x));
                }
            }

            if (activeCells.Count == 0)
            {
                MarkDirty();
                Repaint();
                return;
            }

            // 3. 多源六边形区域生长：按目标块大小投放分散种子，同步向外扩展成块
            int desiredClusters = Mathf.RoundToInt(activeCells.Count / (float)Mathf.Max(1, genTargetClusterSize));
            int seedCount = Mathf.Clamp(desiredClusters, Mathf.Min(allowedColors.Count, activeCells.Count), activeCells.Count);
            GrowColorRegions(activeCells, allowedColors, seedCount, fillRows, maxCol);

            // 4. 邻域平滑 + 小色块吸收，消除大块中的杂色孤球/细碎异色
            SmoothAndAbsorbStrayColors(fillRows, maxCol, genSmoothPasses, genMinClusterSize);

            // 5. 对称模式下镜像到右半区
            if (symmetric)
            {
                for (int y = 0; y < fillRows; y++)
                {
                    for (int x = 0; x < maxCol; x++)
                        SetCell(w - 1 - x, y, currentLevel.GetCell(x, y));
                }
            }

            MarkDirty();
            Repaint();
        }

        private void CleanStrayColorsInCurrentLevel()
        {
            if (currentLevel == null)
                return;

            PushUndoSnapshot();
            SmoothAndAbsorbStrayColors(
                currentLevel.height,
                currentLevel.width,
                Mathf.Max(1, genSmoothPasses),
                Mathf.Max(2, genMinClusterSize));
            MarkDirty();
            Repaint();
        }

        private void PruneDisconnectedOccupiedCells(int rowLimit, int colLimit)
        {
            var connected = new bool[rowLimit * colLimit];
            var queue = new Queue<GridPosition>();

            for (int x = 0; x < colLimit; x++)
            {
                if (currentLevel.GetCell(x, 0) >= 0)
                {
                    connected[x] = true;
                    queue.Enqueue(new GridPosition(0, x));
                }
            }

            while (queue.Count > 0)
            {
                GridPosition cur = queue.Dequeue();
                HexGridNeighbor.GetNeighbors(cur, neighborBuffer);
                for (int i = 0; i < neighborBuffer.Count; i++)
                {
                    GridPosition nb = neighborBuffer[i];
                    if (nb.Row < 0 || nb.Row >= rowLimit || nb.Col < 0 || nb.Col >= colLimit)
                        continue;

                    int idx = nb.Row * colLimit + nb.Col;
                    if (connected[idx] || currentLevel.GetCell(nb.Col, nb.Row) < 0)
                        continue;

                    connected[idx] = true;
                    queue.Enqueue(nb);
                }
            }

            for (int y = 0; y < rowLimit; y++)
            {
                for (int x = 0; x < colLimit; x++)
                {
                    if (!connected[y * colLimit + x] && currentLevel.GetCell(x, y) >= 0)
                        SetCell(x, y, -1);
                }
            }
        }

        private void GrowColorRegions(List<GridPosition> activeCells, List<int> allowedColors, int seedCount, int rowLimit, int colLimit)
        {
            // 先全部重置为待染色状态 (-2)，保留空洞 (-1)
            for (int i = 0; i < activeCells.Count; i++)
                SetCell(activeCells[i].Col, activeCells[i].Row, -2);

            // 打乱可用颜色作为循环发色池，保证各颜色比例均衡
            var shuffledColors = new List<int>(allowedColors);
            for (int i = shuffledColors.Count - 1; i > 0; i--)
            {
                int swapIdx = UnityEngine.Random.Range(0, i + 1);
                int tmp = shuffledColors[i];
                shuffledColors[i] = shuffledColors[swapIdx];
                shuffledColors[swapIdx] = tmp;
            }

            // 贪心挑选间距较远的种子点，避免色块过度碎裂或挤在角落
            var seeds = new List<GridPosition>(seedCount);
            var minDistSq = new float[activeCells.Count];
            for (int i = 0; i < minDistSq.Length; i++)
                minDistSq[i] = float.MaxValue;

            int firstIdx = UnityEngine.Random.Range(0, activeCells.Count);
            seeds.Add(activeCells[firstIdx]);

            while (seeds.Count < seedCount)
            {
                GridPosition lastSeed = seeds[seeds.Count - 1];
                int bestIdx = -1;
                float bestScore = -1f;

                for (int i = 0; i < activeCells.Count; i++)
                {
                    GridPosition cell = activeCells[i];
                    float dx = (cell.Col + ((cell.Row & 1) * 0.5f)) - (lastSeed.Col + ((lastSeed.Row & 1) * 0.5f));
                    float dy = (cell.Row - lastSeed.Row) * 0.866f;
                    float d2 = dx * dx + dy * dy;
                    if (d2 < minDistSq[i])
                        minDistSq[i] = d2;

                    if (minDistSq[i] <= 0.001f)
                        continue;

                    // 轻微随机扰动使色块边界更自然
                    float score = minDistSq[i] * UnityEngine.Random.Range(0.75f, 1.25f);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestIdx = i;
                    }
                }

                if (bestIdx < 0)
                    break;
                seeds.Add(activeCells[bestIdx]);
            }

            var frontier = new List<GridPosition>(activeCells.Count);
            for (int i = 0; i < seeds.Count; i++)
            {
                GridPosition seed = seeds[i];
                int color = shuffledColors[i % shuffledColors.Count];
                SetCell(seed.Col, seed.Row, color);
                frontier.Add(seed);
            }

            // 随机从前沿弹出并向外扩张，形成有机的同色片区
            while (frontier.Count > 0)
            {
                int pickIdx = UnityEngine.Random.Range(0, frontier.Count);
                GridPosition cur = frontier[pickIdx];
                frontier[pickIdx] = frontier[frontier.Count - 1];
                frontier.RemoveAt(frontier.Count - 1);

                int curColor = currentLevel.GetCell(cur.Col, cur.Row);
                HexGridNeighbor.GetNeighbors(cur, neighborBuffer);
                for (int i = 0; i < neighborBuffer.Count; i++)
                {
                    GridPosition nb = neighborBuffer[i];
                    if (nb.Row < 0 || nb.Row >= rowLimit || nb.Col < 0 || nb.Col >= colLimit)
                        continue;
                    if (currentLevel.GetCell(nb.Col, nb.Row) != -2)
                        continue;

                    SetCell(nb.Col, nb.Row, curColor);
                    frontier.Add(nb);
                }
            }

            // 兜底处理与种子不连通的孤立占用格
            for (int i = 0; i < activeCells.Count; i++)
            {
                GridPosition cell = activeCells[i];
                if (currentLevel.GetCell(cell.Col, cell.Row) == -2)
                    SetCell(cell.Col, cell.Row, shuffledColors[UnityEngine.Random.Range(0, shuffledColors.Count)]);
            }
        }

        private void SmoothAndAbsorbStrayColors(int rowLimit, int colLimit, int smoothPasses, int minClusterSize)
        {
            if (currentLevel == null || rowLimit <= 0 || colLimit <= 0)
                return;

            var colorNeighborCounts = new Dictionary<int, int>();

            // 第一阶段：多数表决平滑，清除被异色包围的孤球或细突出
            for (int pass = 0; pass < smoothPasses; pass++)
            {
                var pendingChanges = new List<KeyValuePair<GridPosition, int>>();

                for (int y = 0; y < rowLimit; y++)
                {
                    for (int x = 0; x < colLimit; x++)
                    {
                        int selfColor = currentLevel.GetCell(x, y);
                        if (selfColor < 0)
                            continue;

                        colorNeighborCounts.Clear();
                        int sameCount = 0;
                        int dominantOtherColor = -1;
                        int dominantOtherCount = 0;

                        HexGridNeighbor.GetNeighbors(new GridPosition(y, x), neighborBuffer);
                        for (int i = 0; i < neighborBuffer.Count; i++)
                        {
                            GridPosition nb = neighborBuffer[i];
                            if (nb.Row < 0 || nb.Row >= rowLimit || nb.Col < 0 || nb.Col >= colLimit)
                                continue;

                            int nbColor = currentLevel.GetCell(nb.Col, nb.Row);
                            if (nbColor < 0)
                                continue;

                            if (nbColor == selfColor)
                            {
                                sameCount++;
                            }
                            else
                            {
                                colorNeighborCounts.TryGetValue(nbColor, out int cnt);
                                cnt++;
                                colorNeighborCounts[nbColor] = cnt;
                                if (cnt > dominantOtherCount)
                                {
                                    dominantOtherCount = cnt;
                                    dominantOtherColor = nbColor;
                                }
                            }
                        }

                        if (dominantOtherColor >= 0 && (sameCount == 0 || dominantOtherCount >= 4))
                            pendingChanges.Add(new KeyValuePair<GridPosition, int>(new GridPosition(y, x), dominantOtherColor));
                    }
                }

                if (pendingChanges.Count == 0)
                    break;

                for (int i = 0; i < pendingChanges.Count; i++)
                    SetCell(pendingChanges[i].Key.Col, pendingChanges[i].Key.Row, pendingChanges[i].Value);
            }

            // 第二阶段：合并任何小于 minClusterSize 的同色小连通块到最常相邻的颜色
            if (minClusterSize <= 1)
                return;

            var visited = new bool[rowLimit * colLimit];
            var queue = new Queue<GridPosition>();
            var component = new List<GridPosition>();
            var borderColorCounts = new Dictionary<int, int>();

            for (int iter = 0; iter < 12; iter++)
            {
                bool absorbedAny = false;
                System.Array.Clear(visited, 0, visited.Length);

                for (int y = 0; y < rowLimit; y++)
                {
                    for (int x = 0; x < colLimit; x++)
                    {
                        int idx = y * colLimit + x;
                        if (visited[idx])
                            continue;

                        int compColor = currentLevel.GetCell(x, y);
                        if (compColor < 0)
                            continue;

                        visited[idx] = true;
                        queue.Clear();
                        component.Clear();
                        borderColorCounts.Clear();
                        queue.Enqueue(new GridPosition(y, x));

                        while (queue.Count > 0)
                        {
                            GridPosition cur = queue.Dequeue();
                            component.Add(cur);

                            HexGridNeighbor.GetNeighbors(cur, neighborBuffer);
                            for (int i = 0; i < neighborBuffer.Count; i++)
                            {
                                GridPosition nb = neighborBuffer[i];
                                if (nb.Row < 0 || nb.Row >= rowLimit || nb.Col < 0 || nb.Col >= colLimit)
                                    continue;

                                int nbColor = currentLevel.GetCell(nb.Col, nb.Row);
                                if (nbColor < 0)
                                    continue;

                                if (nbColor == compColor)
                                {
                                    int nbIdx = nb.Row * colLimit + nb.Col;
                                    if (!visited[nbIdx])
                                    {
                                        visited[nbIdx] = true;
                                        queue.Enqueue(nb);
                                    }
                                }
                                else
                                {
                                    borderColorCounts.TryGetValue(nbColor, out int cnt);
                                    borderColorCounts[nbColor] = cnt + 1;
                                }
                            }
                        }

                        if (component.Count >= minClusterSize || borderColorCounts.Count == 0)
                            continue;

                        int targetColor = -1;
                        int bestBorderCount = -1;
                        foreach (var kvp in borderColorCounts)
                        {
                            if (kvp.Value > bestBorderCount)
                            {
                                bestBorderCount = kvp.Value;
                                targetColor = kvp.Key;
                            }
                        }

                        if (targetColor >= 0)
                        {
                            for (int i = 0; i < component.Count; i++)
                                SetCell(component[i].Col, component[i].Row, targetColor);
                            absorbedAny = true;
                        }
                    }
                }

                if (!absorbedAny)
                    break;
            }
        }

        private void RecalculateStatsAndFloating()
        {
            statsDirty = false;
            floatingCells.Clear();
            colorCounts.Clear();
            totalBallCount = 0;

            if (currentLevel == null || currentLevel.grid == null)
                return;

            // 1. 统计球数
            for (int y = 0; y < currentLevel.height; y++)
            {
                for (int x = 0; x < currentLevel.width; x++)
                {
                    int c = currentLevel.GetCell(x, y);
                    if (c < 0)
                        continue;

                    totalBallCount++;
                    colorCounts.TryGetValue(c, out int count);
                    colorCounts[c] = count + 1;
                }
            }

            // 2. BFS 查找所有从第 0 行连通的球
            visitedSet.Clear();
            bfsQueue.Clear();

            for (int x = 0; x < currentLevel.width; x++)
            {
                if (currentLevel.GetCell(x, 0) >= 0)
                {
                    var p = new GridPosition(0, x);
                    visitedSet.Add(p);
                    bfsQueue.Enqueue(p);
                }
            }

            while (bfsQueue.Count > 0)
            {
                GridPosition cur = bfsQueue.Dequeue();
                HexGridNeighbor.GetNeighbors(cur, neighborBuffer);

                for (int i = 0; i < neighborBuffer.Count; i++)
                {
                    GridPosition next = neighborBuffer[i];
                    if (next.Row < 0 || next.Row >= currentLevel.height ||
                        next.Col < 0 || next.Col >= currentLevel.width)
                    {
                        continue;
                    }

                    if (currentLevel.GetCell(next.Col, next.Row) < 0)
                        continue;

                    if (visitedSet.Add(next))
                        bfsQueue.Enqueue(next);
                }
            }

            // 3. 收集所有不连通的悬空球
            for (int y = 0; y < currentLevel.height; y++)
            {
                for (int x = 0; x < currentLevel.width; x++)
                {
                    if (currentLevel.GetCell(x, y) >= 0)
                    {
                        var p = new GridPosition(y, x);
                        if (!visitedSet.Contains(p))
                            floatingCells.Add(p);
                    }
                }
            }

            // 4. 实时计算自动匹配建议发射球数
            estimatedShotCount = LevelShotCalculator.EstimateFromLevelData(
                currentLevel, 1f, 10, 5, out _, out estimatedClusterCount);
        }

        private Color GetColorEntryColor(int index)
        {
            if (colorConfig == null || index < 0 || index >= colorConfig.colors.Count)
                return Color.white;

            Material mat = colorConfig.colors[index].material;
            if (mat == null)
                return Color.white;

            if (mat.HasProperty("_Color"))
                return mat.GetColor("_Color");
            if (mat.HasProperty("_BaseColor"))
                return mat.GetColor("_BaseColor");
            return mat.color;
        }

        private void SetCell(int x, int y, int value)
        {
            int index = y * currentLevel.width + x;
            if (index >= 0 && index < currentLevel.grid.Count)
                currentLevel.grid[index] = value;
        }

        private void PushUndoSnapshot()
        {
            if (currentLevel == null || currentLevel.grid == null)
                return;

            undoStack.Add(new LevelSnapshot
            {
                width = currentLevel.width,
                height = currentLevel.height,
                shotCount = currentLevel.shotCount,
                grid = currentLevel.grid.ToArray(),
                lockedGrid = currentLevel.lockedGrid != null ? currentLevel.lockedGrid.ToArray() : null,
                stoneGrid = currentLevel.stoneGrid != null ? currentLevel.stoneGrid.ToArray() : null
            });

            if (undoStack.Count > MaxUndoSteps)
                undoStack.RemoveAt(0);

            redoStack.Clear();
        }

        private void Undo()
        {
            if (undoStack.Count == 0 || currentLevel == null)
                return;

            redoStack.Add(new LevelSnapshot
            {
                width = currentLevel.width,
                height = currentLevel.height,
                shotCount = currentLevel.shotCount,
                grid = currentLevel.grid.ToArray(),
                lockedGrid = currentLevel.lockedGrid != null ? currentLevel.lockedGrid.ToArray() : null,
                stoneGrid = currentLevel.stoneGrid != null ? currentLevel.stoneGrid.ToArray() : null
            });

            LevelSnapshot snap = undoStack[undoStack.Count - 1];
            undoStack.RemoveAt(undoStack.Count - 1);

            ApplySnapshot(snap);
        }

        private void Redo()
        {
            if (redoStack.Count == 0 || currentLevel == null)
                return;

            undoStack.Add(new LevelSnapshot
            {
                width = currentLevel.width,
                height = currentLevel.height,
                shotCount = currentLevel.shotCount,
                grid = currentLevel.grid.ToArray(),
                lockedGrid = currentLevel.lockedGrid != null ? currentLevel.lockedGrid.ToArray() : null,
                stoneGrid = currentLevel.stoneGrid != null ? currentLevel.stoneGrid.ToArray() : null
            });

            LevelSnapshot snap = redoStack[redoStack.Count - 1];
            redoStack.RemoveAt(redoStack.Count - 1);

            ApplySnapshot(snap);
        }

        private void ApplySnapshot(LevelSnapshot snap)
        {
            currentLevel.width = snap.width;
            currentLevel.height = snap.height;
            currentLevel.shotCount = snap.shotCount;
            currentLevel.grid = new List<int>(snap.grid);
            currentLevel.lockedGrid = snap.lockedGrid != null ? new List<int>(snap.lockedGrid) : null;
            currentLevel.stoneGrid = snap.stoneGrid != null ? new List<int>(snap.stoneGrid) : null;
            gridWidth = snap.width;
            gridHeight = snap.height;
            MarkDirty();
            Repaint();
        }

        private void MarkDirty()
        {
            isDirty = true;
            statsDirty = true;
        }

        private void CreateNewLevel()
        {
            currentLevel = new LevelJsonData
            {
                width = gridWidth,
                height = gridHeight,
                grid = new List<int>(new int[gridWidth * gridHeight])
            };

            for (int i = 0; i < currentLevel.grid.Count; i++)
                currentLevel.grid[i] = -1;

            currentFilePath = string.Empty;
            selectedLevelListIndex = -1;
            undoStack.Clear();
            redoStack.Clear();
            isDirty = false;
            statsDirty = true;
            Repaint();
        }

        private void SaveCurrentOrSaveAs()
        {
            if (string.IsNullOrEmpty(currentFilePath))
                SaveAsJson();
            else
                WriteLevelToPath(currentFilePath);
        }

        private void SaveAsJson()
        {
            if (!Directory.Exists(LevelsDir))
                Directory.CreateDirectory(LevelsDir);

            string defaultName = string.IsNullOrEmpty(currentFilePath)
                ? "Level_01"
                : Path.GetFileNameWithoutExtension(currentFilePath);

            string path = EditorUtility.SaveFilePanel("保存关卡 JSON", LevelsDir, defaultName, "json");
            if (string.IsNullOrEmpty(path))
                return;

            WriteLevelToPath(path);
        }

        private void WriteLevelToPath(string path)
        {
            string json = JsonUtility.ToJson(currentLevel, true);
            File.WriteAllText(path, json);
            currentFilePath = path;
            isDirty = false;

            AssetDatabase.Refresh();
            RefreshLevelList();
            Debug.Log($"<color=green>关卡已保存至:</color> {path}");
        }

        private void LoadFromJsonDialog()
        {
            if (!Directory.Exists(LevelsDir))
                Directory.CreateDirectory(LevelsDir);

            string path = EditorUtility.OpenFilePanel("加载关卡 JSON", LevelsDir, "json");
            if (string.IsNullOrEmpty(path))
                return;

            LoadLevelFromPath(path);
        }

        private void LoadLevelFromPath(string path)
        {
            if (!File.Exists(path))
                return;

            string json = File.ReadAllText(path);
            LevelJsonData loaded = JsonUtility.FromJson<LevelJsonData>(json);
            if (loaded == null || loaded.grid == null)
            {
                Debug.LogError("解析 JSON 失败，请检查文件格式！");
                return;
            }

            // 若 JSON 数组长度与宽高不匹配则自动对齐，防止越界
            int expected = loaded.width * loaded.height;
            while (loaded.grid.Count < expected)
                loaded.grid.Add(-1);
            if (loaded.grid.Count > expected)
                loaded.grid.RemoveRange(expected, loaded.grid.Count - expected);

            currentLevel = loaded;
            gridWidth = currentLevel.width;
            gridHeight = currentLevel.height;
            currentFilePath = path;
            undoStack.Clear();
            redoStack.Clear();
            isDirty = false;
            statsDirty = true;

            RefreshLevelList();
            Repaint();
            Debug.Log($"<color=cyan>成功加载关卡:</color> {path}");
        }

        private void SaveAndPlayInScene()
        {
            SaveCurrentOrSaveAs();
            if (string.IsNullOrEmpty(currentFilePath))
                return;

            string levelName = Path.GetFileNameWithoutExtension(currentFilePath);
            LevelManager lm = FindObjectOfType<LevelManager>();
            if (lm != null)
            {
                UnityEditor.Undo.RecordObject(lm, "Set Test Level Name");
                lm.jsonFileName = levelName;
                EditorUtility.SetDirty(lm);
            }

            if (!EditorApplication.isPlaying)
                EditorApplication.isPlaying = true;
            else if (lm != null)
                lm.RestartLevel();
        }

        private void DrawStatusBar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            {
                string fileText = string.IsNullOrEmpty(currentFilePath)
                    ? "未命名关卡"
                    : Path.GetFileName(currentFilePath);
                if (isDirty) fileText += " *";

                GUILayout.Label($"文件: {fileText}", GUILayout.Width(200));

                string hoverText = hoveredCell.Row >= 0
                    ? $"格 ({hoveredCell.Row}, {hoveredCell.Col})  值: {currentLevel.GetCell(hoveredCell.Col, hoveredCell.Row)}"
                    : "格 (-, -)";
                GUILayout.Label(hoverText, GUILayout.Width(170));

                GUILayout.FlexibleSpace();
                GUILayout.Label("快捷键: Ctrl+Z/Y 撤销重做 | Ctrl+S 保存 | B/G/E/I 切工具 | M 镜像 | Alt+左键 吸管",
                    EditorStyles.miniLabel);
            }
            EditorGUILayout.EndHorizontal();
        }
    }
}
