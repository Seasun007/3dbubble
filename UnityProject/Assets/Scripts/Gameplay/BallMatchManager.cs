using System;
using System.Collections.Generic;
using UnityEngine;

namespace HexBubble
{
    public class BallMatchManager : MonoBehaviour
    {
        [SerializeField]
        private BallGrid grid;

        [SerializeField]
        private BallDetachManager detachManager;

        [SerializeField]
        private BallLauncher launcher;

        [Tooltip("可选：接入后消除会参与计分。留空则不影响原有流程。")]
        [SerializeField]
        private BubbleGameFlow gameFlow;

        [Tooltip("可选：用于区分奖励球与普通球，奖励球单独计分")]
        [SerializeField]
        private BonusBallManager bonusManager;

        public event Action<
            BallView,
            BallView,
            Vector3,
            Vector3
        > DifferentColorHit;

        private ConnectedRegionFinder regionFinder;

        // 零 GC 复用缓存：用于合并撞击点两侧的同色连通簇
        private readonly HashSet<BallView> mergedMatchedSet = new HashSet<BallView>();
        private readonly List<BallView> mergedMatchedBalls = new List<BallView>(32);
        private readonly List<GridPosition> localNeighbors = new List<GridPosition>(6);

        [Header("消除规则")]
        [SerializeField]
        private int minMatchCount = 3;

        [Header("道具规则")]
        [Tooltip("染色球命中异色球时的染色范围：默认只把被撞到的异色连通块染成发射球颜色并掉落")]
        [SerializeField]
        private DyeTargetScope dyeTargetScope = DyeTargetScope.HitConnectedRegion;

        [SerializeField]
        private BallPool pool;

        private void Awake()
        {
            if (grid == null)
                grid = FindObjectOfType<BallGrid>();

            if (detachManager == null)
                detachManager = GetComponent<BallDetachManager>();

            if (launcher == null)
                launcher = FindObjectOfType<BallLauncher>();

            if (gameFlow == null)
                gameFlow = FindObjectOfType<BubbleGameFlow>();

            if (bonusManager == null)
                bonusManager = FindObjectOfType<BonusBallManager>();

            if (pool == null)
                pool = FindObjectOfType<BallPool>();

            regionFinder = new ConnectedRegionFinder(grid);
        }

        public void HandleProjectileHit(
            BallView projectile,
            BallView hitBall,
            Vector3 originalCollisionPosition,
            Vector3 originalProjectileDirection,
            PropType activeProp = PropType.None)
        {
            if (projectile == null ||
                hitBall == null ||
                grid == null)
            {
                if (activeProp == PropType.Dye)
                    PropSystem.RefundOne(PropType.Dye, "染色球未命中，已返还");

                if (launcher != null)
                    launcher.OnRoundResolved();

                return;
            }

#if UNITY_EDITOR
            Debug.Log(
                $"<color=cyan>[碰撞] 发射球={projectile.ColorType} " +
                $"被撞球={hitBall.ColorType} 道具={activeProp}</color>"
            );
#endif

            // 奖励球当墙壁用：只反弹，不吸附、不匹配。
            // 发射球的反弹由 ProjectileController 的物理反弹负责，
            // 这里只需要把它当作一次「本回合结束」即可。
            if (IsBonusBall(hitBall))
            {
#if UNITY_EDITOR
                Debug.Log(
                    "<color=yellow>[奖励球] 视为墙壁，反弹不吸附</color>"
                );
#endif

                if (launcher != null)
                    launcher.OnRoundResolved();

                return;
            }

            // 石头球障碍：不可同色三消、不可染色；撞击时产生沉重震动与碎石尘土火花，发射球正常吸附在旁边
            if (hitBall.IsStone)
            {
                if (activeProp == PropType.Dye)
                    PropSystem.RefundOne(PropType.Dye, "石头球无法染色，道具已返还");

                hitBall.PlayStoneHitFeedback();
                BallFlightEffects.Get().PlayImpact(
                    hitBall.transform.position,
                    Vector2.up,
                    new Color(0.76f, 0.74f, 0.68f, 1f),
                    BallImpactKind.Land);
                GameAudioManager.PlayPegHit();

                ResolveDifferentColorHit(
                    projectile,
                    hitBall,
                    originalCollisionPosition,
                    originalProjectileDirection);
                return;
            }

            // 染色球道具：命中同色无效并返还次数；命中异色则把球阵目标球染成发射球颜色
            if (activeProp == PropType.Dye)
            {
                if (projectile.ColorType == hitBall.ColorType)
                {
                    PropSystem.RefundOne(PropType.Dye, "命中同色球，染色球无效并已返还");
                    // 继续走正常同色判定
                }
                else
                {
                    ResolveDyeBallHit(projectile, hitBall, originalCollisionPosition);
                    return;
                }
            }

            if (projectile.ColorType != hitBall.ColorType)
            {
#if UNITY_EDITOR
                Debug.Log(
                    "<color=yellow>[异色] 触发方向目标吸附事件</color>"
                );
#endif

                ResolveDifferentColorHit(
                    projectile,
                    hitBall,
                    originalCollisionPosition,
                    originalProjectileDirection
                );

                return;
            }

#if UNITY_EDITOR
            Debug.Log(
                "<color=green>[同色] BFS 连通同色球</color>"
            );
#endif

            mergedMatchedSet.Clear();
            mergedMatchedBalls.Clear();

            // 1. 先加入被撞球所在的同色连通块
            AddUniqueRegion(regionFinder.Find(hitBall));

            // 2. 用发射球球心找到 hitBall 周围最近的空邻格作为落点，
            //    再复用 FindFromVirtualPosition 合并落点四周 6 个邻格的所有同色区域
            if (hitBall.HasGridPosition)
            {
                Vector3 centerRef = projectile.transform.position;
                GridPosition landingCell = new GridPosition(-1, -1);
                float bestSqrDist = float.MaxValue;

                localNeighbors.Clear();
                grid.GetNeighbors(hitBall.GridPosition, localNeighbors);

                for (int i = 0; i < localNeighbors.Count; i++)
                {
                    GridPosition cand = localNeighbors[i];
                    if (!grid.IsInside(cand) || !grid.IsEmpty(cand))
                        continue;

                    float d2 = (grid.GetWorldPosition(cand) - centerRef).sqrMagnitude;
                    if (d2 < bestSqrDist)
                    {
                        bestSqrDist = d2;
                        landingCell = cand;
                    }
                }

                if (landingCell.Row >= 0)
                {
                    AddUniqueRegion(
                        regionFinder.FindFromVirtualPosition(landingCell, projectile.ColorType)
                    );
                }
            }

            List<BallView> matchedBalls = mergedMatchedBalls;

            int totalCount =
                matchedBalls.Count +
                (projectile.HasGridPosition ? 0 : 1);

#if UNITY_EDITOR
            Debug.Log(
                $"<color=green>[同色] 连通数={matchedBalls.Count}, " +
                $"含发射球={totalCount}</color>"
            );
#endif

            if (totalCount < minMatchCount)
            {
#if UNITY_EDITOR
                Debug.Log(
                    $"<color=orange>[同色] 不足{minMatchCount}个，转为方向吸附</color>"
                );
#endif

                ResolveDifferentColorHit(
                    projectile,
                    hitBall,
                    originalCollisionPosition,
                    originalProjectileDirection
                );

                return;
            }

            if (!projectile.HasGridPosition &&
                !matchedBalls.Contains(projectile))
            {
                matchedBalls.Add(projectile);
            }

            DoDetachAndFloating(
                matchedBalls,
                hitBall.transform.position
            );

            if (launcher != null)
                launcher.OnRoundResolved();
        }

        private void AddUniqueRegion(List<BallView> region)
        {
            if (region == null)
                return;

            for (int i = 0; i < region.Count; i++)
            {
                BallView b = region[i];
                if (b != null && !b.IsReleased && mergedMatchedSet.Add(b))
                    mergedMatchedBalls.Add(b);
            }
        }

        private void ResolveDyeBallHit(
            BallView projectile,
            BallView hitBall,
            Vector3 impactWorldPos)
        {
            if (pool == null)
                pool = FindObjectOfType<BallPool>();

            int newColor = projectile.ColorType;
            int hitColor = hitBall.ColorType;
            List<BallView> targets = new List<BallView>(64);

            if (dyeTargetScope == DyeTargetScope.HitConnectedRegion)
            {
                List<BallView> region = regionFinder.Find(hitBall);
                if (region != null)
                    targets.AddRange(region);
            }
            else
            {
                for (int r = 0; r < grid.RowCount; r++)
                {
                    for (int c = 0; c < grid.ColumnCount; c++)
                    {
                        BallView b = grid.GetBall(new GridPosition(r, c));
                        if (b == null || b.IsReleased || IsBonusBall(b) || b.ColorType < 0)
                            continue;

                        if (dyeTargetScope == DyeTargetScope.EntireGrid || b.ColorType == hitColor)
                            targets.Add(b);
                    }
                }
            }

            Color dyeFxColor = Color.white;
            if (pool != null)
                pool.TryGetColorOfType(newColor, out dyeFxColor);

            BallFlightEffects fx = BallFlightEffects.Get();
            fx.PlayImpact(impactWorldPos, Vector2.up, dyeFxColor, BallImpactKind.Land);

            int fxStep = Mathf.Max(1, targets.Count / 16);
            int dyedCount = 0;

            List<BallView> dyedList = new List<BallView>(targets.Count + 8);
            HashSet<BallView> dyedSet = new HashSet<BallView>();

            for (int i = 0; i < targets.Count; i++)
            {
                BallView b = targets[i];
                if (b == null || b.IsReleased)
                    continue;

                if (pool != null && pool.TryApplyColor(b, newColor))
                {
                    dyedCount++;
                    if (dyedSet.Add(b))
                        dyedList.Add(b);

                    if (i % fxStep == 0 || b == hitBall)
                    {
                        fx.PlayImpact(b.transform.position, Vector2.up, dyeFxColor, BallImpactKind.Land);
                    }
                }
            }

            // 把染完色后与命中球连通的原有同色球也一并纳入消除掉落
            List<BallView> newlyConnected = regionFinder.Find(hitBall);
            if (newlyConnected != null)
            {
                for (int i = 0; i < newlyConnected.Count; i++)
                {
                    BallView nb = newlyConnected[i];
                    if (nb != null && !nb.IsReleased && dyedSet.Add(nb))
                        dyedList.Add(nb);
                }
            }

            if (!projectile.HasGridPosition && dyedSet.Add(projectile))
                dyedList.Add(projectile);

            if (dyedList.Count > 0)
            {
                // 染完色后直接触发同色消除与悬空掉落，连同发射球一起滚落进篮子并计分
                DoDetachAndFloating(dyedList, hitBall.transform.position);
            }
            else if (pool != null && !projectile.IsReleased)
            {
                pool.Release(projectile);
            }

            if (launcher != null)
            {
                launcher.InvalidateColorCache();
                launcher.OnRoundResolved();
            }

#if UNITY_EDITOR
            Debug.Log($"<color=magenta>[染色球] 成功染色 {dyedCount} 颗，共触发 {dyedList.Count} 颗掉落消除（目标色={newColor}）</color>");
#endif
        }

        private void ResolveDifferentColorHit(
            BallView projectile,
            BallView hitBall,
            Vector3 collisionPosition,
            Vector3 projectileDirection)
        {
            if (DifferentColorHit != null)
            {
                DifferentColorHit.Invoke(
                    projectile,
                    hitBall,
                    collisionPosition,
                    projectileDirection
                );
            }
            else if (launcher != null)
            {
                launcher.OnRoundResolved();
            }
        }

        /// <summary>
        /// 判断是否为奖励球。奖励球只当墙壁，不参与任何消除/吸附。
        /// </summary>
        private bool IsBonusBall(BallView ball)
        {
            if (ball == null)
                return false;

            // 奖励球的颜色索引恒为 BonusColorIndex(-1)，这是最可靠的判定，
            // 不依赖 BonusBallManager 是否已初始化。
            if (ball.ColorType == BonusBallManager.BonusColorIndex)
                return true;

            return bonusManager != null && bonusManager.IsBonusBall(ball);
        }

        /// <summary>
        /// 预判：以当前颜色命中 hitBall 时，是否会不经吸附直接触发同色消除。
        /// 供瞄准预测与实际消除逻辑保持一致。
        /// </summary>
        public bool WillTriggerImmediateMatch(BallView hitBall, int projectileColorType)
        {
            if (hitBall == null ||
                projectileColorType < 0 ||
                grid == null ||
                IsBonusBall(hitBall) ||
                hitBall.ColorType != projectileColorType)
            {
                return false;
            }

            if (regionFinder == null)
                regionFinder = new ConnectedRegionFinder(grid);

            return regionFinder.CountFromBall(hitBall) + 1 >= minMatchCount;
        }

        /// <summary>
        /// 预判：以当前颜色落在指定网格格位时，是否会触发同色消除。
        /// </summary>
        public bool WillTriggerMatchAtCell(GridPosition virtualPosition, int projectileColorType)
        {
            if (grid == null || projectileColorType < 0 || virtualPosition.Row < 0)
                return false;

            if (regionFinder == null)
                regionFinder = new ConnectedRegionFinder(grid);

            return regionFinder.CountFromVirtualPosition(virtualPosition, projectileColorType) + 1 >= minMatchCount;
        }

        public void ResolveMatch(BallView centerBall)
        {
            if (centerBall == null ||
                !centerBall.HasGridPosition ||
                grid == null)
            {
                if (launcher != null)
                    launcher.OnRoundResolved();

                return;
            }

            List<BallView> matched =
                regionFinder.Find(centerBall);

#if UNITY_EDITOR
            Debug.Log(
                $"<color=green>[ResolveMatch] " +
                $"{centerBall.name} 连通数={matched.Count}</color>"
            );
#endif

            if (matched.Count < minMatchCount)
            {
                if (launcher != null)
                    launcher.OnRoundResolved();

                return;
            }

            DoDetachAndFloating(
                matched,
                centerBall.transform.position
            );

            if (launcher != null)
                launcher.OnRoundResolved();
        }

        // 新增：发射球不进入网格，直接参与同色消除
        public bool TryResolveVirtualMatch(
            BallView projectile,
            GridPosition virtualPosition,
            Vector3 popCenter)
        {
            if (projectile == null ||
                grid == null ||
                projectile.HasGridPosition)
            {
                return false;
            }

            List<BallView> matched =
                regionFinder.FindFromVirtualPosition(
                    virtualPosition,
                    projectile.ColorType
                );

            int totalCount = matched.Count + 1;

#if UNITY_EDITOR
            Debug.Log(
                $"<color=cyan>[虚拟消除预判] " +
                $"位置={virtualPosition}，" +
                $"周围同色球={matched.Count}，" +
                $"加上发射球={totalCount}</color>"
            );
#endif

            if (totalCount < minMatchCount)
                return false;

            // 停止发射组件，避免消除后继续执行飞行逻辑
            ProjectileController controller =
                projectile.GetComponent<ProjectileController>();

            if (controller != null)
                controller.StopProjectile();

            Collider projectileCollider =
                projectile.GetComponent<Collider>();

            if (projectileCollider != null)
                projectileCollider.enabled = true;

            // 发射球不进入网格，直接加入掉落列表
            matched.Add(projectile);

#if UNITY_EDITOR
            Debug.Log(
                "<color=green>[虚拟消除] 达到消除条件，" +
                "发射球直接参与消除，不执行球阵后退</color>"
            );
#endif

            DoDetachAndFloating(
                matched,
                popCenter
            );

            if (launcher != null)
                launcher.OnRoundResolved();

            return true;
        }

        private void DoDetachAndFloating(
            List<BallView> matchedBalls,
            Vector3 popCenter)
        {
            if (matchedBalls == null ||
                matchedBalls.Count == 0)
            {
                return;
            }

            if (detachManager == null)
            {
                Debug.LogError(
                    "BallMatchManager 缺少 BallDetachManager"
                );

                return;
            }

            // 拆分锁住的球与未锁定的球：
            //   - 被锁住的球（IsLocked）：本次消除只打破锁链，保留在球阵原位；下次再消才会真正掉落！
            //   - 未锁定的球（含发射球）：正常计分并脱离掉落。
            List<BallView> unlockedToDetach = new List<BallView>(matchedBalls.Count);
            List<BallView> locksBroken = null;

            for (int i = 0; i < matchedBalls.Count; i++)
            {
                BallView ball = matchedBalls[i];
                if (ball == null)
                    continue;

                if (ball.HasGridPosition && ball.IsLocked)
                {
                    if (locksBroken == null)
                        locksBroken = new List<BallView>(8);
                    locksBroken.Add(ball);
                }
                else
                {
                    unlockedToDetach.Add(ball);
                }
            }

            if (locksBroken != null && locksBroken.Count > 0)
            {
                BallFlightEffects lockFx = BallFlightEffects.Get();
                Color crystalBurstColor = new Color(1.0f, 0.84f, 0.30f, 1f);
                Color iceShardColor = new Color(1.0f, 0.96f, 0.78f, 1f);
                for (int i = 0; i < locksBroken.Count; i++)
                {
                    BallView lockedBall = locksBroken[i];
                    if (lockedBall != null && lockedBall.TryBreakLock())
                    {
                        lockedBall.PlayLockBreakFeedback();
                        Vector3 pos = lockedBall.transform.position;
                        // 双层碎晶特效：纯白冰晶碎片冲击 + 冰蓝透明水晶爆裂光环
                        lockFx.PlayImpact(pos, Vector2.up, iceShardColor, BallImpactKind.Land);
                        lockFx.PlayPopBurst(pos, crystalBurstColor, 0.44f);
                    }
                }

                GameAudioManager.PlayPegHit();
#if UNITY_EDITOR
                Debug.Log($"<color=cyan>[冰晶护盾] 本次消除震碎了 {locksBroken.Count} 颗球的水晶保护壳（保留在球阵，下次消除掉落）</color>");
#endif
            }

            // 计分：仅统计真正脱离消除的未锁定球（奖励球单独计奖励分）
            int normalCount = 0;

            if (bonusManager == null)
                bonusManager = FindObjectOfType<BonusBallManager>();

            for (int i = 0; i < unlockedToDetach.Count; i++)
            {
                BallView ball = unlockedToDetach[i];

                if (ball == null)
                    continue;

                if (IsBonusBall(ball))
                {
                    if (bonusManager != null)
                        bonusManager.ReportBonusCleared(ball);
                }
                else
                {
                    normalCount++;
                }
            }

            if (gameFlow != null && normalCount > 0)
                gameFlow.ReportClear(normalCount);

            // 球阵颜色分布变了，通知发射器重算权重
            if (launcher != null)
                launcher.InvalidateColorCache();

            if (unlockedToDetach.Count > 0)
            {
                detachManager.DetachMatchedBalls(
                    grid,
                    unlockedToDetach,
                    popCenter
                );
            }

            List<BallView> floating =
                FindFloatingBalls();

            if (floating.Count > 0)
            {
                int floatingNormalCount = 0;
                for (int i = 0; i < floating.Count; i++)
                {
                    BallView fb = floating[i];
                    if (fb == null)
                        continue;

                    if (IsBonusBall(fb))
                    {
                        if (bonusManager != null)
                            bonusManager.ReportBonusCleared(fb);
                    }
                    else
                    {
                        // 失去全部上方支撑而悬空掉落的锁球，随掉落自动破锁释放
                        if (fb.IsLocked)
                            fb.SetLocked(false);

                        floatingNormalCount++;
                    }
                }

                if (gameFlow != null && floatingNormalCount > 0)
                    gameFlow.ReportFloatingClear(floatingNormalCount);

#if UNITY_EDITOR
                Debug.Log(
                    $"<color=orange>[悬空] " +
                    $"{floating.Count} 个失去支撑的球，直接掉落（普通球计分={floatingNormalCount}）</color>"
                );
#endif

                detachManager.DetachFloatingBalls(
                    grid,
                    floating,
                    popCenter
                );
            }

            TriggerMatchFeel(matchedBalls, floating, popCenter);

            int totalCleared = unlockedToDetach.Count + floating.Count;
            ClearBannerController.Instance?.TryShow(totalCleared, popCenter);

            if (grid != null)
                grid.RequestShiftForward();
        }

        private void TriggerMatchFeel(
            List<BallView> matchedBalls,
            List<BallView> floatingBalls,
            Vector3 popCenter)
        {
            float spacing = grid != null ? grid.Spacing : 1f;
            int matchCount = matchedBalls != null ? matchedBalls.Count : 0;
            int floatCount = floatingBalls != null ? floatingBalls.Count : 0;

            Color shockColor = Color.white;
            if (matchedBalls != null && launcher != null)
            {
                for (int i = 0; i < matchedBalls.Count; i++)
                {
                    BallView b = matchedBalls[i];
                    if (b != null && b.ColorType >= 0 && launcher.TryGetColorOfType(b.ColorType, out shockColor))
                        break;
                }
            }

            float comboRatio = Mathf.Clamp01((matchCount + floatCount - 3) / 9f);
            BallFlightEffects fx = BallFlightEffects.Get();
            fx.PlayShockwave(
                popCenter,
                shockColor,
                spacing * 0.48f,
                Mathf.Lerp(1.50f, 3.10f, comboRatio)
            );

            // 同色球簇内部拉出放射状能量连锁光弧，按距中心距离波浪蔓延引爆整片同色球
            if (matchedBalls != null && matchCount >= 2)
            {
                Vector3[] positions = new Vector3[matchCount];
                float[] dists = new float[matchCount];
                int validPosCount = 0;

                for (int i = 0; i < matchCount; i++)
                {
                    if (matchedBalls[i] == null)
                        continue;

                    Vector3 pos = matchedBalls[i].transform.position;
                    positions[validPosCount] = pos;
                    dists[validPosCount] = Vector3.Distance(pos, popCenter);
                    validPosCount++;
                }

                float maxLinkDistSqr = (spacing * 2.15f) * (spacing * 2.15f);
                int arcsEmitted = 0;
                const int maxArcsPerMatch = 16;

                for (int i = 0; i < validPosCount && arcsEmitted < maxArcsPerMatch; i++)
                {
                    Vector3 targetPos = positions[i];
                    float myDist = dists[i];
                    if (myDist < spacing * 0.35f)
                        continue;

                    // 优先连向更靠近命中中心的最近同色邻球，形成自然的树状扩散电弧
                    Vector3 parentPos = popCenter;
                    float bestParentDistSqr = (targetPos - popCenter).sqrMagnitude;

                    for (int j = 0; j < validPosCount; j++)
                    {
                        if (j == i || dists[j] >= myDist - 0.05f)
                            continue;

                        float d2 = (targetPos - positions[j]).sqrMagnitude;
                        if (d2 < bestParentDistSqr && d2 <= maxLinkDistSqr)
                        {
                            bestParentDistSqr = d2;
                            parentPos = positions[j];
                        }
                    }

                    float waveDelay = Mathf.Clamp(myDist * 0.015f, 0f, 0.12f);
                    float arcWidth = Mathf.Lerp(0.22f, 0.34f, comboRatio);
                    fx.PlayMatchChainArc(parentPos, targetPos, shockColor, arcWidth, waveDelay, 0.34f);
                    arcsEmitted++;
                }

                // 大团同色消除（>= 6 颗）在团块质心补一层协同冲击波，避免大簇只有碰撞点亮
                if (validPosCount >= 6)
                {
                    Vector3 clusterCenter = Vector3.zero;
                    for (int i = 0; i < validPosCount; i++)
                        clusterCenter += positions[i];
                    clusterCenter /= validPosCount;

                    if ((clusterCenter - popCenter).sqrMagnitude > spacing * spacing * 0.6f)
                    {
                        fx.PlayShockwave(
                            clusterCenter,
                            shockColor,
                            spacing * 0.44f,
                            Mathf.Lerp(1.35f, 2.25f, comboRatio)
                        );
                    }
                }
            }

            // 大片悬空球脱离时，在悬空团质心补一层金色庆典星尘反馈
            if (floatCount >= 3 && floatingBalls != null)
            {
                Vector3 floatCenter = Vector3.zero;
                int validCount = 0;
                for (int i = 0; i < floatingBalls.Count; i++)
                {
                    if (floatingBalls[i] != null)
                    {
                        floatCenter += floatingBalls[i].transform.position;
                        validCount++;
                    }
                }

                if (validCount > 0)
                {
                    floatCenter /= validCount;
                    fx.PlayShockwave(
                        floatCenter,
                        new Color(1f, 0.88f, 0.38f, 1f),
                        spacing * 0.44f,
                        Mathf.Lerp(1.30f, 2.35f, Mathf.Clamp01((floatCount - 3) / 10f))
                    );
                }
            }

            BallImpactFeedback.Get().PlayMatchFeedback(
                grid,
                popCenter,
                matchCount,
                floatCount,
                spacing
            );
        }

        private List<BallView> FindFloatingBalls()
        {
            var supported =
                new HashSet<GridPosition>();

            var queue =
                new Queue<GridPosition>();

            // 支撑锚点 = 行 0 上的所有球。
            // 奖励球固定占据最上面几行，它们本身就是天花板，
            // 必须一起作为锚点，否则奖励球下方整个球阵会被误判成悬空。
            for (int c = 0; c < grid.ColumnCount; c++)
            {
                GridPosition pos =
                    new GridPosition(0, c);

                if (!grid.IsEmpty(pos))
                {
                    supported.Add(pos);
                    queue.Enqueue(pos);
                }
            }

            List<GridPosition> neighbors =
                new List<GridPosition>();

            while (queue.Count > 0)
            {
                GridPosition current = queue.Dequeue();

                grid.GetNeighbors(
                    current,
                    neighbors
                );

                foreach (GridPosition next in neighbors)
                {
                    if (grid.IsInside(next) &&
                        !grid.IsEmpty(next) &&
                        supported.Add(next))
                    {
                        queue.Enqueue(next);
                    }
                }
            }

            List<BallView> floating =
                new List<BallView>();

            for (int r = 0; r < grid.RowCount; r++)
            {
                for (int c = 0; c < grid.ColumnCount; c++)
                {
                    GridPosition pos =
                        new GridPosition(r, c);

                    if (grid.IsEmpty(pos))
                        continue;

                    BallView ball =
                        grid.GetBall(pos);

                    if (ball != null &&
                        !ball.HasGridPosition)
                    {
                        Debug.LogWarning(
                            $"网格脏状态：单元格({r},{c})有球，" +
                            "但球 HasGridPosition=false"
                        );

                        continue;
                    }

                    // 奖励球不参与悬空判定：它当墙壁用，永远不掉，
                    // 只有清空后的掉落演出才让它掉。
                    if (ball != null && IsBonusBall(ball))
                        continue;

                    if (ball != null &&
                        !supported.Contains(pos))
                    {
                        floating.Add(ball);
                    }
                }
            }

            return floating;
        }
    }
}