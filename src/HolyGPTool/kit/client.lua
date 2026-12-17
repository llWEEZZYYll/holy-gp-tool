-- Holy GP Tool live preview, client side.
--
-- The tool sends the timecycle open in its editor, at the time picked there, and this
-- puts it on top of the game as a timecycle modifier, with FiveM's own natives - so what
-- you see is the game drawing it, not an imitation. A modifier is a layer over the
-- weather's own timecycle: every setting the tool sends wins, the rest is the pack you
-- have installed. The clock and the weather are held where the tool puts them.
--
--   F2  fly / walk          while flying: WASD move, Space / Ctrl up / down, Shift faster

local SPOT = vector4(-1336.25, -3044.0, 13.95, 330.0)   -- Los Santos airport runway: wide sky all round
local NAME = 'holy_gp_preview'

local hour, weather = 12.0, nil
local active = false
local accepted = nil
local flying = false
local note, noteUntil = nil, 0

local function say(text) note, noteUntil = text, GetGameTimer() + 5000 end

-- The settings this game build takes on a modifier. Anything else sent is skipped and
-- counted, never guessed at.
local function acceptedVars()
    if accepted then return accepted end
    accepted = {}
    for i = 0, GetTimecycleVarCount() - 1 do accepted[GetTimecycleVarNameByIndex(i)] = true end
    return accepted
end

local function clearPreview()
    ClearTimecycleModifier()
    if active then RemoveTimecycleModifier(NAME) end
    active = false
end

RegisterNetEvent('holygp:preview', function(data)
    if type(data) ~= 'table' then return end
    clearPreview()
    if data.clear then say('Live preview off: the installed pack') TriggerServerEvent('holygp:result', 0, 0, '') return end
    if CreateTimecycleModifier(NAME) == -1 then
        TriggerServerEvent('holygp:result', 0, 0, 'the game would not make a timecycle modifier')
        return
    end
    local ok, skipped, take = 0, 0, acceptedVars()
    for name, pair in pairs(data.vars or {}) do
        if take[name] and type(pair) == 'table' then
            SetTimecycleModifierVar(NAME, name, (tonumber(pair[1]) or 0) + 0.0, (tonumber(pair[2]) or 0) + 0.0)
            ok = ok + 1
        else
            skipped = skipped + 1
        end
    end
    SetTimecycleModifier(NAME)
    SetTimecycleModifierStrength((tonumber(data.strength) or 1.0) + 0.0)
    active = true
    say(('Live preview: %s at %s'):format(tostring(data.label or 'timecycle'), tostring(data.time or '')))
    TriggerServerEvent('holygp:result', ok, skipped, '')
end)

RegisterNetEvent('holygp:time', function(h)
    h = tonumber(h)
    if h then hour = h end
end)

RegisterNetEvent('holygp:weather', function(w)
    if type(w) ~= 'string' then return end
    weather = w
    ClearOverrideWeather()
    ClearWeatherTypePersist()
    SetWeatherTypeNowPersist(w)
    SetWeatherTypeNow(w)
    SetOverrideWeather(w)
end)

local function loadModel(model)
    RequestModel(model)
    local deadline = GetGameTimer() + 10000
    while not HasModelLoaded(model) and GetGameTimer() < deadline do Wait(0) end
    return HasModelLoaded(model)
end

local function spawnPlayer()
    local model = `mp_m_freemode_01`
    if loadModel(model) then
        SetPlayerModel(PlayerId(), model)
        SetModelAsNoLongerNeeded(model)
    end
    local ped = PlayerPedId()
    SetPedDefaultComponentVariation(ped)
    RequestCollisionAtCoord(SPOT.x, SPOT.y, SPOT.z)
    SetEntityCoordsNoOffset(ped, SPOT.x, SPOT.y, SPOT.z, false, false, false)
    NetworkResurrectLocalPlayer(SPOT.x, SPOT.y, SPOT.z, SPOT.w, true, true)
    SetEntityHeading(ped, SPOT.w)
    ClearPedTasksImmediately(ped)
    FreezeEntityPosition(ped, false)
    SetEntityInvincible(ped, true)
    SetMaxWantedLevel(0)
    ShutdownLoadingScreen()
    ShutdownLoadingScreenNui()
    DoScreenFadeIn(500)
end

-- Flying, to look at the sky and the city from anywhere.
local function setFlying(on)
    flying = on
    local ped = PlayerPedId()
    FreezeEntityPosition(ped, on)
    SetEntityCollision(ped, not on, not on)
    SetEntityVisible(ped, not on, false)
    if not on then ClearFocus() end
    say(on and 'Flying (F2 to walk)' or 'Walking')
end
RegisterCommand('holygp_fly', function() setFlying(not flying) end, false)
RegisterKeyMapping('holygp_fly', 'GP preview: fly / walk', 'keyboard', 'F2')

CreateThread(function()
    local speed = 1.2
    while true do
        Wait(0)
        if flying then
            local ped = PlayerPedId()
            local pos = GetEntityCoords(ped)
            local rot = GetGameplayCamRot(2)
            local pitch, yaw = math.rad(rot.x), math.rad(rot.z)
            local forward = vector3(-math.sin(yaw) * math.cos(pitch), math.cos(yaw) * math.cos(pitch), math.sin(pitch))
            local right = vector3(math.cos(yaw), math.sin(yaw), 0.0)
            local step = speed
            if IsControlPressed(0, 21) then step = step * 4.0 end
            local move = vector3(0.0, 0.0, 0.0)
            if IsControlPressed(0, 32) then move = move + forward end
            if IsControlPressed(0, 33) then move = move - forward end
            if IsControlPressed(0, 34) then move = move - right end
            if IsControlPressed(0, 35) then move = move + right end
            if IsControlPressed(0, 22) then move = move + vector3(0.0, 0.0, 1.0) end
            if IsControlPressed(0, 36) then move = move - vector3(0.0, 0.0, 1.0) end
            if #move > 0.01 then
                local to = pos + move * step
                SetEntityCoordsNoOffset(ped, to.x, to.y, to.z, false, false, false)
                pos = to
            end
            SetEntityHeading(ped, rot.z)
            SetFocusPosAndVel(pos.x, pos.y, pos.z, 0.0, 0.0, 0.0)
            DisableControlAction(0, 22, true)
            DisableControlAction(0, 36, true)
        end
    end
end)

-- Arriving: on the runway, then the tool's preview, time and weather come in.
CreateThread(function()
    while not NetworkIsPlayerActive(PlayerId()) do Wait(100) end
    spawnPlayer()
    TriggerServerEvent('holygp:ready')
    while true do
        Wait(500)
        if IsEntityDead(PlayerPedId()) then Wait(1500) spawnPlayer() end
    end
end)

-- The clock held at the tool's time; the weather held too, since the game drifts back to its own.
CreateThread(function()
    while true do
        local h = math.floor(hour) % 24
        local m = math.floor((hour - math.floor(hour)) * 60)
        PauseClock(true)
        NetworkOverrideClockTime(h, m, 0)
        if weather then SetOverrideWeather(weather) end
        SetEntityInvincible(PlayerPedId(), true)
        Wait(1000)
    end
end)

local function drawLine(text, y)
    SetTextFont(4)
    SetTextScale(0.0, 0.38)
    SetTextColour(255, 255, 255, 215)
    SetTextOutline()
    SetTextEntry('STRING')
    AddTextComponentString(text)
    DrawText(0.015, y)
end

-- An empty world, and what's going on in the corner.
CreateThread(function()
    while true do
        Wait(0)
        SetPedDensityMultiplierThisFrame(0.0)
        SetScenarioPedDensityMultiplierThisFrame(0.0, 0.0)
        SetVehicleDensityMultiplierThisFrame(0.0)
        SetRandomVehicleDensityMultiplierThisFrame(0.0)
        SetParkedVehicleDensityMultiplierThisFrame(0.0)
        drawLine(('HOLY GP LIVE PREVIEW   %02d:%02d   F2 fly / walk'):format(math.floor(hour) % 24, math.floor((hour % 1) * 60)), 0.015)
        if note and GetGameTimer() < noteUntil then drawLine(note, 0.045) end
    end
end)

AddEventHandler('onResourceStop', function(name)
    if name ~= GetCurrentResourceName() then return end
    clearPreview()
    if flying then setFlying(false) end
end)
