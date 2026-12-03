using UnityEngine;
using UnityEditor;
using System.IO;
using System.Collections.Generic;

// 注意：这个编辑器直接依赖 HexBubble 命名空间下的数据结构
namespace HexBubble.EditorTools
{
    public class LevelEditorWindow : EditorWindow
    {
        private BallColorConfig colorConfig;
        private LevelJsonData currentLevel;
        
        private int gridWidth = 9;
        private int gridHeight = 15;
        private float cellSize = 30f;
        private int selectedColorIndex = 0;
        
        private Vector2 scrollPos;

        [MenuItem("Tools/HexBubble/关卡编辑器 (Level Editor)")]
        public static void ShowWindow()
        {
            GetWindow<LevelEditorWindow>("关卡编辑器");
        }

        private void OnEnable()
        {
            if (currentLevel == null) CreateNewLevel();
        }

        private void OnGUI()
        {
            // 顶部工具栏
            GUILayout.BeginHorizontal(EditorStyles.toolbar);
            if (GUILayout.Button("新建关卡", EditorStyles.toolbarButton)) CreateNewLevel();
            if (GUILayout.Button("保存 JSON (到 Resources)", EditorStyles.toolbarButton)) SaveToJson();
            if (GUILayout.Button("加载 JSON", EditorStyles.toolbarButton)) LoadFromJson();
            GUILayout.EndHorizontal();

            GUILayout.Space(10);

            // 颜色配置选择
            colorConfig = (BallColorConfig)EditorGUILayout.ObjectField("颜色配置 (必填)", colorConfig, typeof(BallColorConfig), false);
            if (colorConfig == null)
            {
                EditorGUILayout.HelpBox("请先创建一个 BallColorConfig 资产，并拖入此处！\n（没有它，你无法看到具体颜色，且无法正确生成关卡）", MessageType.Warning);
                return;
            }

            // 网格尺寸设置
            GUILayout.BeginVertical("box");
            gridWidth = EditorGUILayout.IntSlider("宽度 (列数)", gridWidth, 3, 30);
            gridHeight = EditorGUILayout.IntSlider("高度 (行数)", gridHeight, 3, 40);
            cellSize = EditorGUILayout.Slider("格子缩放", cellSize, 10f, 60f);
            if (GUILayout.Button("应用尺寸 (将清空当前画布)")) CreateNewLevel();
            GUILayout.EndVertical();

            GUILayout.Space(10);

            // 动态调色板
            GUILayout.BeginVertical("box");
            GUILayout.Label("调色板 (左键绘制，右键擦除空位)", EditorStyles.boldLabel);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < colorConfig.colors.Count; i++)
            {
                Color col = colorConfig.colors[i].material != null ? colorConfig.colors[i].material.color : Color.white;
                GUI.backgroundColor = col;
                bool isSelected = (selectedColorIndex == i);
                
                // 选中时按钮显示 "●" 标记
                if (GUILayout.Toggle(isSelected, isSelected ? "●" : "", "Button", GUILayout.Width(30), GUILayout.Height(30)))
                {
                    selectedColorIndex = i;
                }
            }
            GUI.backgroundColor = Color.white;
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.Space(10);

            // 绘图网格
            scrollPos = GUILayout.BeginScrollView(scrollPos);
            DrawGrid();
            GUILayout.EndScrollView();
        }

        private void DrawGrid()
        {
            if (currentLevel == null) return;

            // 预留出整个网格的绘制区域
            Rect gridRect = GUILayoutUtility.GetRect(currentLevel.width * cellSize, currentLevel.height * cellSize);
            EditorGUI.DrawRect(gridRect, new Color(0.12f, 0.12f, 0.12f));

            Event e = Event.current;

            for (int y = 0; y < currentLevel.height; y++)
            {
                for (int x = 0; x < currentLevel.width; x++)
                {
                    int colorIndex = currentLevel.GetCell(x, y);
                    
                    // 计算当前格子的绘制区域
                    Rect cellRect = new Rect(
                        gridRect.x + x * cellSize, 
                        gridRect.y + y * cellSize, 
                        cellSize - 1f, // 留 1 像素做网格线
                        cellSize - 1f
                    );

                    // ★ 视觉优化：奇数行向右偏移半格，完美预览游戏中的六角网格效果
                    if (y % 2 != 0) cellRect.x += cellSize * 0.5f;

                    // 绘制格子颜色
                    if (colorIndex < 0)
                    {
                        EditorGUI.DrawRect(cellRect, new Color(0.2f, 0.2f, 0.2f)); // 空位显示深灰色
                    }
                    else
                    {
                        Color col = Color.white;
                        if (colorIndex < colorConfig.colors.Count && colorConfig.colors[colorIndex].material != null)
                            col = colorConfig.colors[colorIndex].material.color;
                        EditorGUI.DrawRect(cellRect, col);
                    }

                    // 鼠标交互逻辑
                    if (e.type == EventType.MouseDown || e.type == EventType.MouseDrag)
                    {
                        if (cellRect.Contains(e.mousePosition))
                        {
                            if (e.button == 0) // 左键涂色
                            {
                                SetCell(x, y, selectedColorIndex);
                                Repaint();
                            }
                            else if (e.button == 1) // 右键擦除 (-1)
                            {
                                SetCell(x, y, -1);
                                Repaint();
                            }
                            e.Use(); // 消耗事件，防止影响外层 ScrollView
                        }
                    }
                }
            }
        }

        private void SetCell(int x, int y, int value)
        {
            int index = y * currentLevel.width + x;
            if (index >= 0 && index < currentLevel.grid.Count)
            {
                currentLevel.grid[index] = value;
            }
        }

        private void CreateNewLevel()
        {
            currentLevel = new LevelJsonData
            {
                width = gridWidth,
                height = gridHeight,
                grid = new List<int>(new int[gridWidth * gridHeight])
            };
            // 默认全部填充为 -1（空）
            for (int i = 0; i < currentLevel.grid.Count; i++) currentLevel.grid[i] = -1;
            Repaint();
        }

        private void SaveToJson()
        {
            // 强制保存到 Resources/Levels 目录下，方便游戏打包后通过 Resources.Load 读取
            string dir = "Assets/Resources/Levels";
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

            string path = EditorUtility.SaveFilePanel("保存关卡 JSON", dir, "Level_01", "json");
            if (string.IsNullOrEmpty(path)) return;

            // 格式化 JSON 并保存
            string json = JsonUtility.ToJson(currentLevel, true);
            File.WriteAllText(path, json);
            
            AssetDatabase.Refresh();
            Debug.Log($"<color=green>关卡已保存至:</color> {path}");
        }

        private void LoadFromJson()
        {
            string dir = "Assets/Resources/Levels";
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

            string path = EditorUtility.OpenFilePanel("加载关卡 JSON", dir, "json");
            if (string.IsNullOrEmpty(path)) return;

            string json = File.ReadAllText(path);
            currentLevel = JsonUtility.FromJson<LevelJsonData>(json);
            
            if (currentLevel != null)
            {
                gridWidth = currentLevel.width;
                gridHeight = currentLevel.height;
                Repaint();
                Debug.Log($"<color=cyan>成功加载关卡: </color> {path}");
            }
            else
            {
                Debug.LogError("解析 JSON 失败，请检查文件格式！");
            }
        }
    }
}