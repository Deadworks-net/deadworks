#include "CBasePlayerController.hpp"

#include <cstddef>
#include <cstring>

#include <iserver.h>
#include <serversideclient.h>
#include <interfaces/interfaces.h>

#include "../Deadworks.hpp"
#include "../../SDK/CCitadelPlayerController.hpp"

namespace deadworks {
namespace hooks {

// The fields ForceFullUpdate writes, checked against the live engine2.
static_assert(offsetof(CServerSideClientBase, m_nDeltaTick) == 0x15C);
static_assert(offsetof(CServerSideClientBase, m_nHltvReplayDeltaTick) == 0x160);
static_assert(offsetof(CServerSideClientBase, m_nForceWaitForTick) == 0x9DC);

// Makes the engine send the client an uncompressed snapshot next. The sourcesdk's CServerSideClientBase::ForceFullUpdate()
// only clears m_nDeltaTick, which does nothing once a reliable delta has gone out: the engine deltas from
// max(m_nDeltaTick, m_nHltvReplayDeltaTick), and the latter is really "last reliable delta tick" (set on every reliable
// delta while sv_disable_reliable_delta_retransmit is on). m_nForceWaitForTick is cleared too, or a full update that is
// still waiting for its ack would hold snapshots back and then overwrite m_nDeltaTick when that ack arrives.
static void ForceFullUpdate(CServerSideClientBase *client) {
    client->m_nDeltaTick = -1;
    client->m_nHltvReplayDeltaTick = -1;
    client->m_nForceWaitForTick = -1;
}

// A new hero pawn mid-connection can freeze the client for good (0 HP, blank portrait, can't move or look,
// "Prediction time ... is less than sim time" spam). client.dll's OnHeroPawnChanged calls ForceFullUpdate("pawn swapped")
// whenever m_hHeroPawn arrives while the hero pawn it last tracked still exists, even if the value is the same. The
// client then drops every delta until a full update comes, but the engine can miss the request (it treats the client's
// -1 ack as "no change") and never send one. Sending the full update from the same frame as the swap means the new pawn
// never arrives as a delta at all.
//
// Only m_hHeroPawn matters: the client never asks for a full update over m_hPawn. Every death swaps in an observer pawn
// and then the same hero back, so neither needs one (#99 reports it breaking Street Brawl's item draft). Don't compare
// teams instead: ChangeTeam moves the current pawn too, so a plugin's ChangeTeam + SelectHero, or TakeOverHero, looks
// like a same-team swap, and TakeOverHero then freezes the client.
static bool BringsNewHeroPawn(CCitadelPlayerController *controller, CBasePlayerPawn *pawn, CEntityHandle handle) {
    // The game writes m_hHeroPawn after SetPawn, so a match means the player is getting their own hero back.
    return handle.ToInt() != controller->m_hHeroPawn.Get().ToInt() && std::strcmp(pawn->GetClassname(), "observer") != 0;
}

void __fastcall Hook_CBasePlayerController_SetPawn(CBasePlayerController *thisptr, CBasePlayerPawn *pPawn, bool bRetainOldPawnTeam, bool bCopyMovementState, bool bAllowTeamMismatch, bool bPreserveMovementState) {
    const int oldPawn = thisptr->m_hPawn.Get().ToInt();

    g_CBasePlayerController_SetPawn.call<void>(thisptr, pPawn, bRetainOldPawnTeam, bCopyMovementState, bAllowTeamMismatch, bPreserveMovementState);

    const CEntityHandle newPawn = thisptr->m_hPawn.Get();
    if (!pPawn || !newPawn.IsValid() || newPawn.ToInt() == oldPawn || !g_pNetworkServerService)
        return;

    if (!BringsNewHeroPawn(static_cast<CCitadelPlayerController *>(thisptr), pPawn, newPawn))
        return;

    auto *server = g_pNetworkServerService->GetIGameServer();
    if (!server)
        return;

    auto *client = server->GetClientBySlot(CPlayerSlot(thisptr->GetEntityIndex().Get() - 1));
    if (!client || client->IsFakeClient() || client->IsHLTV() || !client->IsInGame())
        return;

    ForceFullUpdate(client);
    g_Log->Debug("New hero pawn for slot {}; forcing a full update", client->GetPlayerSlot().Get());
}

} // namespace hooks
} // namespace deadworks
