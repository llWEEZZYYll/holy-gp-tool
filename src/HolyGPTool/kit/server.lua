-- Holy GP Tool live preview, server side.
-- The tool reads this server's console and types commands into it. The commands
-- only work from the console (source 0), never from a player.

AddEventHandler('playerJoining', function()
    print(('[holygp] joined %s'):format(GetPlayerName(source) or 'player'))
end)

AddEventHandler('playerDropped', function()
    print('[holygp] left')
end)

local preview, hour, weather = nil, nil, nil

-- holygp_preview: the tool has written preview.json beside this script. Read here,
-- so the console line stays short however many settings the timecycle has.
RegisterCommand('holygp_preview', function(source)
    if source ~= 0 then return end
    local raw = LoadResourceFile(GetCurrentResourceName(), 'preview.json')
    local data = raw and json.decode(raw)
    if type(data) ~= 'table' then print('[holygp] preview missing') return end
    preview = data
    TriggerClientEvent('holygp:preview', -1, data)
end, true)

-- holygp_clear: back to the installed pack's own look.
RegisterCommand('holygp_clear', function(source)
    if source ~= 0 then return end
    preview = { clear = true }
    TriggerClientEvent('holygp:preview', -1, preview)
end, true)

-- holygp_time <hour, 0-24>: the clock set there and held.
RegisterCommand('holygp_time', function(source, args)
    if source ~= 0 then return end
    local h = tonumber(args[1])
    if not h or h < 0 or h > 24 then return end
    hour = h
    TriggerClientEvent('holygp:time', -1, h)
end, true)

-- holygp_weather <WEATHER>: that weather, set now and held.
RegisterCommand('holygp_weather', function(source, args)
    if source ~= 0 then return end
    local w = args[1]
    if not w or not w:match('^[%u_]+$') then return end
    weather = w
    TriggerClientEvent('holygp:weather', -1, w)
end, true)

-- The player's game is ready: it gets whatever is being previewed.
RegisterNetEvent('holygp:ready', function()
    local src = source
    print('[holygp] ready')
    if hour then TriggerClientEvent('holygp:time', src, hour) end
    if weather then TriggerClientEvent('holygp:weather', src, weather) end
    if preview then TriggerClientEvent('holygp:preview', src, preview) end
end)

-- What the game made of a preview.
RegisterNetEvent('holygp:result', function(ok, skipped, err)
    if err and err ~= '' then
        print('[holygp] preview failed ' .. tostring(err))
    else
        print(('[holygp] preview applied %d of %d'):format(tonumber(ok) or 0, (tonumber(ok) or 0) + (tonumber(skipped) or 0)))
    end
end)
