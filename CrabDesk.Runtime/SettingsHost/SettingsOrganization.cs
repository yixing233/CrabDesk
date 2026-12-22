using System.Text.Json;
using System.Text.Json.Serialization;
using CrabDesk.Core;
using CrabDesk.Core.SettingsProtocol;

namespace CrabDesk.Runtime;

// One session per settings window. Only the host retains actionable previews.
internal sealed partial class SettingsOrganization(CrabDeskRuntime runtime)
{
    private static readonly JsonSerializerOptions Strict = new(SettingsProtocolJson.Options)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    private sealed record RulePreview(Guid Id, long Revision, string Rules, IReadOnlyList<OrganizationDecision> Decisions);
    private RulePreview? _rules;

    public async Task<SettingsResponseEnvelope> HandleAsync(SettingsRequestEnvelope request)
    {
        try
        {
            var result = request.Method.StartsWith("ai.", StringComparison.Ordinal)
                ? await AiAsync(request.Method, request.Params)
                : Rules(request.Method, request.Params);
            return new() { Id = request.Id, Result = result };
        }
        catch (InvalidOperationException error)
        {
            return new() { Id = request.Id, Error = new("organizationError", error.Message) };
        }
        catch (Exception)
        {
            return new() { Id = request.Id, Error = new("invalidParams", "整理请求无效，请刷新后重试。") };
        }
    }

    public void Disconnect()
    {
        _rules = null;
        ResetAi();
    }

    private static string Wire<T>(T value) where T : Enum => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

    private static object Rule(OrganizationRule rule) => new
    {
        rule.Id, rule.Title, rule.Enabled, rule.Priority, rule.NamePattern, rule.Extensions,
        ItemKinds = rule.ItemKinds.Select(kind => Wire(kind)).ToArray(),
        Action = Wire(rule.Action), rule.TargetBoxId
    };

    private object[] AllRules() => runtime.State.OrganizationRules.OrderBy(rule => rule.Priority).Select(Rule).ToArray();
    private string RuleState() => JsonSerializer.Serialize(new
    {
        runtime.State.Organization, runtime.State.OrganizationRules,
        Boxes = runtime.State.Boxes.Select(box => new { box.Id, box.Title, box.IsMappedFolder })
    });

    private object Rules(string method, JsonElement args)
    {
        if (method == "organization.get")
            return new
            {
                Settings = runtime.State.Organization, Rules = AllRules(), Conflicts = runtime.GetOrganizationRuleConflicts(),
                CanUndo = runtime.CanUndoOrganization,
                Boxes = runtime.State.Boxes.Where(box => !box.IsMappedFolder).Select(box => new { box.Id, box.Title }).ToArray()
            };

        if (Running) throw new InvalidOperationException("请先等待 AI 整理完成或取消。");
        var previous = _rules;
        _rules = null;
        switch (method)
        {
            case "organization.set":
                var patch = args.GetProperty("patch").Deserialize<RuleSettings>(Strict) ?? throw new JsonException();
                if (patch.Enabled is { } enabled) runtime.SetOrganizationEnabled(enabled);
                if (patch.RunOnStartup is { } startup) runtime.SetRunRulesOnStartup(startup);
                if (patch.RunOnDesktopChanges is { } realtime) runtime.SetRunRulesOnDesktopChanges(realtime);
                if (patch.ReassignExistingItems is { } reassign) runtime.SetReassignExistingItems(reassign);
                return runtime.State.Organization;
            case "organization.save":
                return Save(args.GetProperty("rule").Deserialize<RuleEdit>(Strict) ?? throw new JsonException());
            case "organization.delete":
                var ids = args.GetProperty("ids").Deserialize<Guid[]>() ?? throw new JsonException();
                if (ids.Length == 0 || ids.Distinct().Count() != ids.Length ||
                    !ids.All(id => runtime.State.OrganizationRules.Any(rule => rule.Id == id)))
                    throw new InvalidOperationException("规则已变化，请刷新后重试。");
                foreach (var id in ids) runtime.DeleteOrganizationRule(id);
                return true;
            case "organization.reorder":
                runtime.ReorderOrganizationRules(args.GetProperty("orderedIds").Deserialize<Guid[]>() ?? throw new JsonException());
                return true;
            case "organization.duplicate":
                return Rule(runtime.DuplicateOrganizationRule(args.GetProperty("id").GetGuid())
                    ?? throw new InvalidOperationException("规则不存在。"));
            case "organization.defaults":
                runtime.InstallDefaultOrganizationRules();
                return AllRules();
            case "organization.preview":
                var decisions = runtime.PreviewOrganizationRules();
                _rules = new(Guid.NewGuid(), runtime.WorkspaceRevision, RuleState(), decisions);
                return new
                {
                    PreviewId = _rules.Id,
                    Decisions = decisions.Select(item => new
                    {
                        item.ItemKey, item.ItemName, item.RuleId, item.RuleTitle,
                        Action = Wire(item.Action), item.TargetBoxId
                    }).ToArray()
                };
            case "organization.apply":
                if (previous is null || previous.Id != args.GetProperty("previewId").GetGuid() ||
                    previous.Revision != runtime.WorkspaceRevision || previous.Rules != RuleState() ||
                    previous.Decisions.Count == 0 || !previous.Decisions.SequenceEqual(runtime.PreviewOrganizationRules()))
                    throw new InvalidOperationException("桌面或规则已变化，请重新预览。");
                var result = runtime.ApplyOrganizationRules();
                return new { result.Assigned, result.Unassigned, result.Ignored, result.InvalidTargets };
            case "organization.undo":
                if (!runtime.CanUndoOrganization) throw new InvalidOperationException("没有可撤销的整理操作。");
                runtime.UndoLastOrganization();
                return true;
            default:
                throw new JsonException();
        }
    }

    private sealed record RuleSettings(bool? Enabled, bool? RunOnStartup, bool? RunOnDesktopChanges, bool? ReassignExistingItems);
    private sealed record RuleEdit(Guid Id, string Title, bool Enabled, int Priority, DesktopItemKind[] ItemKinds,
        string NamePattern, string[] Extensions, OrganizationRuleAction Action, Guid? TargetBoxId);

    private object Save(RuleEdit edit)
    {
        if (edit.Id == Guid.Empty || string.IsNullOrWhiteSpace(edit.Title) || edit.NamePattern is null ||
            edit.ItemKinds is null || edit.Extensions is null || edit.Extensions.Any(item => item is null))
            throw new JsonException();
        var existing = runtime.State.OrganizationRules.FirstOrDefault(rule => rule.Id == edit.Id);
        var target = edit.Action == OrganizationRuleAction.AssignToBox ? edit.TargetBoxId : null;
        if (target is { } id && !runtime.State.Boxes.Any(box => box.Id == id && !box.IsMappedFolder))
            throw new InvalidOperationException("请选择有效的目标盒子。");
        runtime.SaveOrganizationRule(new OrganizationRule
        {
            Id = edit.Id, Title = edit.Title, Enabled = edit.Enabled, BuiltInId = existing?.BuiltInId ?? "",
            NamePattern = edit.NamePattern, Extensions = edit.Extensions.ToList(), ItemKinds = edit.ItemKinds.ToList(),
            Action = edit.Action, TargetBoxId = target,
            TargetBoxIsExplicit = existing?.TargetBoxId == target ? existing?.TargetBoxIsExplicit : target.HasValue
        });
        return Rule(runtime.State.OrganizationRules.Single(rule => rule.Id == edit.Id));
    }
}
