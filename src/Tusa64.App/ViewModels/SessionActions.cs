using Tusa64.Core;
using Tusa64.Profiles;
using Tusa64.Services;

namespace Tusa64.App.ViewModels;

/// <summary>Starting a play session: verify, open the tools and arm AutoStop.</summary>
public static class SessionActions
{
    public static async Task<bool> StartSessionAsync(AppState state, SpeedrunProfile profile, ConfigurationPlan? plan = null, bool dryRun = false)
    {
        plan ??= await state.Configure.PlanAsync(profile);
        var errors = plan.Checks.Where(c => c.Status == CheckStatus.Error).ToList();
        // A pending file change (e.g. splits not generated yet) means "Configurar todo" has not been applied.
        if (errors.Count > 0)
        {
            state.Notify("No se puede iniciar: " + string.Join(" · ", errors.Select(e => $"{e.Name}: {e.Message}")), NotifyLevel.Error);
            return false;
        }
        if (plan.FileChanges.Count > 0)
        {
            state.Notify("Hay cambios de configuración pendientes. Ejecuta 'Configurar todo' y aplica el plan antes de jugar.", NotifyLevel.Warning);
            return false;
        }
        state.Session.LaunchTools(plan);
        if (profile.AutoStop.Enabled)
        {
            await state.Session.StartAutoStopAsync(profile, dryRun);
            state.Notify(dryRun ? "AutoStop en modo simulación (no envía órdenes al timer)." : "AutoStop vigilando la partida.", NotifyLevel.Success);
        }
        else state.Notify("Herramientas abiertas. AutoStop está desactivado en este perfil.", NotifyLevel.Info);
        return true;
    }
}
