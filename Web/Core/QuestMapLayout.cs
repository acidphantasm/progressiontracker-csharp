namespace ProgressionTracker.Web.Core;

using Models;
using SPTarkov.Server.Core.Models.Enums;

public sealed record QuestMapPosition(double X, double Y);

public sealed record QuestMapEdge(string From, string To);

public sealed record QuestMapLane(string TraderId, int Count, double X, double Y, double Width, double Height);

public sealed class QuestMapLayoutData
{
    public Dictionary<string, QuestMapPosition> Positions { get; } = new();

    public List<QuestMapEdge> Edges { get; } = new();

    public List<QuestMapLane> Lanes { get; } = new();

    public double Width { get; set; } = 800;

    public double Height { get; set; } = 500;
}

public static class QuestMapLayout
{
    public const double CardWidth = 248;
    public const double CardHeight = 124;

    public static QuestMapLayoutData BuildGrid(IReadOnlyDictionary<string, QuestNode> graph, HashSet<string> visible)
    {
        var result = new QuestMapLayoutData();
        var nodes = visible
            .Where(graph.ContainsKey)
            .Select(id => graph[id])
            .OrderBy(n => n.TraderId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(n => n.QuestName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var columns = Math.Min(4, Math.Max(1, (int)Math.Ceiling(Math.Sqrt(nodes.Count))));
        for (var i = 0; i < nodes.Count; i++)
        {
            // ReSharper disable once PossibleLossOfFraction
            result.Positions[nodes[i].QuestId] = new QuestMapPosition(40 + i % columns * (CardWidth + 24), 40 + i / columns * (CardHeight + 24));
        }

        if (nodes.Count > 0)
        {
            result.Width = columns * (CardWidth + 24) + 56;
            result.Height = Math.Ceiling(nodes.Count / (double)columns) * (CardHeight + 24) + 56;
        }

        return result;
    }

    public static QuestMapLayoutData BuildByTrader(
        IReadOnlyDictionary<string, QuestNode> graph,
        HashSet<string> visible,
        IEnumerable<string> traderOrder)
    {
        var result = new QuestMapLayoutData();
        var top = 24d;
        var traders = traderOrder.Concat(visible.Where(graph.ContainsKey).Select(id => graph[id].TraderId).Order()).Distinct();

        foreach (var trader in traders)
        {
            var ids = visible.Where(id => graph.TryGetValue(id, out var node) && node.TraderId == trader).ToHashSet();
            if (ids.Count == 0)
            {
                continue;
            }

            var local = Build(graph, ids);
            var height = local.Height + 64;
            result.Lanes.Add(new QuestMapLane(trader, ids.Count, 24, top, local.Width, height));

            foreach (var (id, position) in local.Positions)
            {
                result.Positions[id] = new QuestMapPosition(position.X + 24, position.Y + top + 64);
            }

            result.Width = Math.Max(result.Width, local.Width + 48);
            top += height + 40;
        }

        foreach (var id in result.Positions.Keys)
        {
            foreach (var parent in graph[id].Prerequisites.Distinct().Where(result.Positions.ContainsKey))
            {
                result.Edges.Add(new QuestMapEdge(parent, id));
            }
        }

        result.Height = Math.Max(500, top);
        return result;
    }

    public static HashSet<string> Visible(
        IReadOnlyDictionary<string, QuestNode> graph,
        IReadOnlyDictionary<string, QuestMapStatus> statuses,
        bool currentOnly,
        string trader,
        bool kappaOnly,
        string statusFilter,
        string? pinned)
    {
        var visible = currentOnly
            ? graph.Keys
                .Where(id => statuses.GetValueOrDefault(id) == QuestMapStatus.Available
                             || TrackerView.IsActive(statuses.GetValueOrDefault(id)))
                .ToHashSet()
            : graph.Keys.ToHashSet();

        if (currentOnly)
        {
            foreach (var id in visible.ToArray())
            {
                visible.UnionWith(graph[id].Prerequisites.Where(graph.ContainsKey));
            }

            for (var depth = 0; depth < 2; depth++)
            {
                var upcoming = graph.Values
                    .Where(n => !visible.Contains(n.QuestId) && n.Prerequisites.Count > 0 && statuses.GetValueOrDefault(n.QuestId) is not (QuestMapStatus.Completed or QuestMapStatus.Failed) && n.Prerequisites.All(p => visible.Contains(p) || statuses.GetValueOrDefault(p) == QuestMapStatus.Completed))
                    .Select(n => n.QuestId)
                    .ToArray();
                visible.UnionWith(upcoming);
            }
        }

        if (pinned is not null && graph.TryGetValue(pinned, out var selected))
        {
            visible.Add(pinned);
            visible.UnionWith(selected.Prerequisites.Where(graph.ContainsKey));
            visible.UnionWith(selected.Unlocks.Where(graph.ContainsKey));
        }

        visible.RemoveWhere(id => !graph.TryGetValue(id, out var n) || trader.Length > 0 && n.TraderId != trader || kappaOnly && !n.KappaRequired && !n.KappaContributor || Enum.TryParse<QuestMapStatus>(statusFilter, out var filter) && statuses.GetValueOrDefault(id) != filter);
        return visible;
    }

    public static HashSet<string> Branch(
        IReadOnlyDictionary<string, QuestNode> graph,
        string? anchor,
        IReadOnlyDictionary<string, QuestMapStatus>? statuses = null,
        int completedDepth = int.MaxValue,
        int historyLimit = int.MaxValue,
        IReadOnlyDictionary<string, QuestStatusEnum>? nativeStatuses = null)
    {
        if (anchor is null || !graph.TryGetValue(anchor, out var node))
        {
            return [];
        }

        var result = new HashSet<string>
        {
            anchor
        };
        var visited = new HashSet<string>
        {
            anchor
        };
        var queue = new Queue<(string Id, int CompletedDepth)>();
        queue.Enqueue((anchor, 0));

        while (queue.TryDequeue(out var current))
        {
            foreach (var parent in Parents(graph[current.Id], statuses, nativeStatuses)
                .Where(graph.ContainsKey)
                .OrderBy(id => statuses?.GetValueOrDefault(id) == QuestMapStatus.Completed ? 1 : 0)
                .ThenBy(id => graph[id].QuestName, StringComparer.OrdinalIgnoreCase))
            {
                if (!visited.Add(parent))
                {
                    continue;
                }

                var depth = current.CompletedDepth + (statuses?.GetValueOrDefault(parent) == QuestMapStatus.Completed ? 1 : 0);
                if (depth > completedDepth || result.Count - 1 >= historyLimit)
                {
                    continue;
                }

                result.Add(parent);
                queue.Enqueue((parent, depth));
            }
        }

        result.UnionWith(node.Unlocks.Where(graph.ContainsKey));
        return result;
    }

    private static IEnumerable<string> Parents(
        QuestNode node,
        IReadOnlyDictionary<string, QuestMapStatus>? statuses,
        IReadOnlyDictionary<string, QuestStatusEnum>? nativeStatuses)
    {
        var grouped = node.QuestRequirements.SelectMany(r => r.QuestIds).ToHashSet();
        foreach (var id in node.Prerequisites.Where(id => !grouped.Contains(id)))
        {
            yield return id;
        }

        foreach (var requirement in node.QuestRequirements)
        {
            var satisfied = requirement.QuestIds
                .Where(id => nativeStatuses is not null
                              ? requirement.Statuses.Contains(nativeStatuses.GetValueOrDefault(id, QuestStatusEnum.Locked))
                              : statuses is not null
                             && statuses.GetValueOrDefault(id) switch
                             {
                                 QuestMapStatus.Completed => requirement.Statuses.Contains(QuestStatusEnum.Success),
                                 QuestMapStatus.InProgress => requirement.Statuses.Contains(QuestStatusEnum.Started),
                                 QuestMapStatus.ReadyToTurnIn => requirement.Statuses.Contains(QuestStatusEnum.AvailableForFinish),
                                 QuestMapStatus.Failed => requirement.Statuses.Contains(QuestStatusEnum.Fail),
                                 _ => false
                             })
                .ToList();
            foreach (var id in satisfied.Count > 0 ? satisfied : requirement.QuestIds)
            {
                yield return id;
            }
        }
    }

    public static QuestMapLayoutData Build(IReadOnlyDictionary<string, QuestNode> graph, HashSet<string> visible)
    {
        var result = new QuestMapLayoutData();
        var nodes = graph.Values.Where(n => visible.Contains(n.QuestId)).ToList();
        if (nodes.Count == 0)
        {
            return result;
        }

        var isolated = nodes
            .Where(n => !n.Prerequisites.Any(visible.Contains) && !n.Unlocks.Any(visible.Contains))
            .OrderBy(n => n.TraderId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(n => n.QuestName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var isolatedIds = isolated.Select(n => n.QuestId).ToHashSet();
        var columns = Math.Max(1, Math.Min(6, (int)Math.Ceiling(Math.Sqrt(isolated.Count))));

        for (var i = 0; i < isolated.Count; i++)
        {
            // ReSharper disable once PossibleLossOfFraction
            result.Positions[isolated[i].QuestId] = new QuestMapPosition(64 + i % columns * (CardWidth + 24), 64 + i / columns * (CardHeight + 24));
        }

        var offset = isolated.Count == 0
            ? 64
            : 64 + Math.Ceiling(isolated.Count / (double)columns) * (CardHeight + 24) + 48;

        var ranks = new Dictionary<string, int>();
        var visiting = new HashSet<string>();

        int Rank(string id)
        {
            if (ranks.TryGetValue(id, out var cached))
            {
                return cached;
            }

            if (!visiting.Add(id))
            {
                return 0;
            }

            var parents = graph[id].Prerequisites.Where(visible.Contains).Where(graph.ContainsKey).ToList();
            var rank = parents.Count == 0 ? 0 : parents.Max(Rank) + 1;
            visiting.Remove(id);
            return ranks[id] = rank;
        }

        var connected = nodes.Where(n => !isolatedIds.Contains(n.QuestId)).ToList();
        var groups = connected
            .GroupBy(n => Rank(n.QuestId))
            .OrderBy(g => g.Key)
            .ToDictionary(g => g.Key, g => g.OrderBy(n => n.TraderId, StringComparer.OrdinalIgnoreCase).ThenBy(n => n.QuestName, StringComparer.OrdinalIgnoreCase).ToList());

        var rows = new Dictionary<string, double>();
        foreach (var group in groups.Values)
        {
            for (var i = 0; i < group.Count; i++)
            {
                rows[group[i].QuestId] = i;
            }
        }

        for (var pass = 0; pass < 4; pass++)
        {
            foreach (var tier in pass % 2 == 0 ? groups.Keys.OrderBy(i => i) : groups.Keys.OrderByDescending(i => i))
            {
                var ordered = groups[tier]
                    .OrderBy(n =>
                    {
                        var neighbors = (pass % 2 == 0 ? n.Prerequisites : n.Unlocks).Where(rows.ContainsKey).Select(id => rows[id]).ToList();
                        return neighbors.Count > 0 ? neighbors.Average() : rows[n.QuestId];
                    })
                    .ThenBy(n => n.QuestName, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                groups[tier] = ordered;
                for (var i = 0; i < ordered.Count; i++)
                {
                    rows[ordered[i].QuestId] = i;
                }
            }
        }

        var maxRows = groups.Count == 0 ? 0 : groups.Values.Max(g => g.Count);
        foreach (var (rank, group) in groups)
        {
            for (var i = 0; i < group.Count; i++)
            {
                result.Positions[group[i].QuestId] = new QuestMapPosition(64 + rank * (CardWidth + 108), offset + ((maxRows - group.Count) / 2d + i) * (CardHeight + 28));
            }
        }

        foreach (var node in nodes)
        {
            foreach (var parent in node.Prerequisites.Distinct().Where(result.Positions.ContainsKey))
            {
                result.Edges.Add(new QuestMapEdge(parent, node.QuestId));
            }
        }

        result.Width = result.Positions.Values.Max(p => p.X) + CardWidth + 64;
        result.Height = result.Positions.Values.Max(p => p.Y) + CardHeight + 64;
        return result;
    }
}
