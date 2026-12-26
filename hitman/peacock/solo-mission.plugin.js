// Tells the solo app's corner list which mission is being played. Only reads; changes nothing in the game.
// GET /_wf/solo/mission -> {"contractId": "..."} during a mission, {"contractId": null} otherwise.
// Delete this file to undo.
"use strict"
const { ServerResponse } = require("http")
const { contractSessions } = require("@peacockproject/core/eventHandler")
const { webFeaturesRouter } = require("@peacockproject/core/webFeatures")

module.exports = function soloMission() {
    const marker = Symbol.for("peacock.soloMission")
    if (contractSessions[marker]) return
    contractSessions[marker] = true

    let current = null

    // Peacock adds a session when a mission starts, and again when a save is loaded.
    const set = contractSessions.set
    contractSessions.set = function (id, session) {
        current = session
        return set.call(this, id, session)
    }

    // The game asks for these pages only outside a mission.
    const end = ServerResponse.prototype.end
    ServerResponse.prototype.end = function (...args) {
        if (/^\/profiles\/page\/(Hub|Planning)\b/i.test(this.req?.originalUrl ?? this.req?.url ?? "")) current = null
        return end.apply(this, args)
    }

    webFeaturesRouter.get("/solo/mission", (_req, res) => {
        res.json({ contractId: current && !current.timerEnd ? current.contractId : null })
    })
}
