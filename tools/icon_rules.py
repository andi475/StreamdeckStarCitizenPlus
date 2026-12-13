"""
Hand-checked icon rules for actions the SCK3 profiles don't link.

Each rule is (pattern, icon). The pattern is a regular expression matched against
"<actionmap>-<action>|<label>" (case-insensitive). First match wins.
icon = "" means "no suggestion": blocks a wrong automatic name match.

Run:  python tools/icon_rules.py [path to a dumped actions.js]
It checks that every icon exists, writes window.SC_ICON_RULES into icondata.js and,
when an actions.js is given, prints what each rule matches.
"""
import json, os, re, sys

# Direction pads (3x3 tiles). Read off the images, the numbering is not left-to-right:
PYR = 'flight-movement_Precision-pitch-yaw-roll-%d.png'   # 1 yaw L, 2 pitch up, 5 roll R, 6 roll L, 8 pitch down, 9 yaw R
STR = 'flight-movement_Precision-strafe-%d.png'           # 1 up, 2 fwd, 5 right, 6 left, 8 back, 9 down
LOOK = {'ahead': 'look-view-2.png', 'left': 'look-view-4.png', 'right': 'look-view-6.png'}
CAP = 'Flight-Power-Capacitor-Assignment-%s.png'

RULES = [
    # ---- ship / turret / ground vehicle rotation
    (r'^(spaceship_movement|turret_movement)-(v|turret)_yaw_left\|', PYR % 1),
    (r'^(spaceship_movement|turret_movement)-(v|turret)_yaw_right\|', PYR % 9),
    (r'^(spaceship_movement|turret_movement)-(v|turret)_pitch_up\|', PYR % 2),
    (r'^(spaceship_movement|turret_movement)-(v|turret)_pitch_down\|', PYR % 8),
    (r'^spaceship_movement-v_roll_left\|', PYR % 6),
    (r'^spaceship_movement-v_roll_right\|', PYR % 5),
    (r'^vehicle_driver-v_yaw_left\|', PYR % 1),
    (r'^vehicle_driver-v_yaw_right\|', PYR % 9),
    (r'^vehicle_driver-v_pitch_up\|', PYR % 2),
    (r'^vehicle_driver-v_pitch_down\|', PYR % 8),
    (r'^zero_gravity_(eva|traversal)-(eva|zgt)_roll_left\|', PYR % 6),
    (r'^zero_gravity_(eva|traversal)-(eva|zgt)_roll_right\|', PYR % 5),
    # axes / mouse axes: no single-key icon fits
    (r'-(v|turret|eva|spectate)_?(pitch|yaw|roll|rotatepitch|rotateyaw)(_mouse)?\|', ''),
    (r'-v_toggle_yaw_roll_swap\|', ''),

    # ---- strafing (ship "Throttle - Increase/Decrease" are strafe forward/back)
    (r'^(spaceship_movement-v|zero_gravity_eva-eva)_strafe_up\|', STR % 1),
    (r'^(spaceship_movement-v|zero_gravity_eva-eva)_strafe_forward\|', STR % 2),
    (r'^(spaceship_movement-v|zero_gravity_eva-eva)_strafe_right\|', STR % 5),
    (r'^(spaceship_movement-v|zero_gravity_eva-eva)_strafe_left\|', STR % 6),
    (r'^(spaceship_movement-v|zero_gravity_eva-eva)_strafe_back\|', STR % 8),
    (r'^(spaceship_movement-v|zero_gravity_eva-eva)_strafe_down\|', STR % 9),
    (r'_strafe_(lateral|vertical|longitudinal)', ''),

    # ---- looking around
    (r'-(v_view|eva_view)_yaw_left\|', LOOK['left']),
    (r'-(v_view|eva_view)_yaw_right\|', LOOK['right']),
    (r'-(v_view|eva_view)_(yaw|pitch)', ''),
    (r'^player-gp_rotate(pitch|yaw)\|', ''),
    (r'^player-free_thirdperson_camera\|', 'advanced-camera-control_freeview.png'),
    (r'-v_view_zoom_in\|', 'turret-movement_zoom-in-icon.png'),
    (r'-v_view_zoom_out\|', 'turret-movement_zoom-out-icon.png'),
    (r'-v_view_cycle_fwd\|', 'vehicle-view_cycle-camera-view-text.png'),
    (r'^spaceship_view-v_ads_', 'vehicles-weapons_precision-target_icon.png'),

    # ---- throttle, acceleration, cruise
    (r'-v_power_throttle_(up|max)\|', 'seat-power_throttle_max.png'),
    (r'-v_power_throttle_(down|min)\|', 'seat-power_throttle_min.png'),
    (r'-v_strafe_trim_set_100_', 'seat-power_throttle_max.png'),
    (r'-v_strafe_trim_', ''),
    (r'-v_accel_range_(up|increment)\|', 'flight-movement_increase-acceleration-limit-icon.png'),
    (r'-v_accel_range_(down|decrement)\|', 'flight-movement_decrease-acceleration-limit-text.png'),
    (r'-v_ifcs_throttle_set_normal\|', 'flight-movement_cruise-control-icon.png'),
    (r'-v_ifcs_throttle_set_sticky\|', 'flight-movement_cruise-control-on-text.png'),
    (r'-v_reset_flight_accelerometer|accelerometer', ''),

    # ---- power
    (r'-v_power_set_on\|', 'flight-power_poweron.png'),
    (r'-v_power_set_off\|', 'flight-power_power.png'),
    (r'-v_power_set_thrusters_on\|', 'flight-power_engineon.png'),
    (r'-v_power_set_thrusters_off\|', 'flight-power_engine.png'),
    (r'-v_power_set_shields_on\|', 'flight-power_shieldon.png'),
    (r'-v_power_set_shields_off\|', 'flight-power_shield.png'),
    (r'-v_power_set_weapons_on\|', 'flight-power_weaponon.png'),
    (r'-v_power_set_weapons_off\|', 'flight-power_weapon.png'),
    (r'_assignment_engine_(max|increase)', CAP % '08-engine_combined_increase_max'),
    (r'_assignment_engine_(min|decrease)', CAP % '02-engine_decrease'),
    (r'_assignment_shields?_(max|increase)', CAP % '03-shield_combined_increase_max'),
    (r'_assignment_shields?_(min|decrease)', CAP % '04-shield_decrease'),
    (r'_assignment_weapons?_(max|increase)', CAP % '01-weapon_combined_increase_max'),
    (r'_assignment_weapons?_(min|decrease)', CAP % '06-weapon_decrease'),
    (r'-v_flightready\|', 'flight-power_flightsysready.png'),

    # ---- lights
    (r'^lights_controller-v_lights_on\|', 'llights_lighton-icon.png'),
    (r'^lights_controller-v_lights_off\|', 'lights-lightoff-icon.png'),
    (r'light_amplification', ''),

    # ---- targeting
    (r'-v_target_cycle_all_back\|', 'cycle-targeting_allprevious.png'),
    (r'-v_target_cycle_attacker_back\|', 'cycle-targeting_attackerprevious.png'),
    (r'-v_target_cycle_friendly_back\|', 'cycle-targeting_friendprevious.png'),
    (r'-v_target_cycle_hostile_back\|', 'cycle-targeting_hostileprevious.png'),
    (r'-v_target_cycle_pinned_back\|', 'cycle-targeting_pinprevious.png'),
    (r'-v_target_cycle_pinned_fwd\|', 'cycle-targeting_pinnext.png'),
    (r'-v_target_cycle_subitem_back\|', 'cycle-targeting_subprevious.png'),
    (r'-v_target_cycle_in_view_back\|', 'cycle-targeting_visibleprevious.png'),
    (r'-v_target_cycle_in_view_fwd\|', 'cycle-targeting_visiblenext.png'),
    (r'-v_target_toggle_pin_index_([123])_', None),   # -> vehicles-targeting_pin0N (filled in below)
    (r'-v_target_(un)?pin_selected', 'vehicles-targeting_pintarget.png'),
    (r'-v_target_lock_selected\|', 'vehicles-targeting_locktarget.png'),
    (r'-v_target_tracking_auto_zoom\|', 'vehicles-targeting_autozoom.png'),
    (r'-v_look_ahead_enable\|', 'vehicles-targeting-lookahead.png'),
    (r'-v_look_ahead_start_target_tracking\|', 'vehicles-targeting_target-tracking.png'),

    # ---- weapons, missiles, salvage, seats
    (r'-v_weapon_gimbals_state_set_locked\|', 'vehicles-weapons_lock-gimbal_icon.png'),
    (r'-v_weapon_preset_next', 'general-ui_next.png'),
    (r'-v_weapon_launch_missile_cinematic\|', 'vehicles-missiles_cinematic-cam_icon.png'),
    (r'-v_salvage_toggle_gimbal_mode\|', 'vehicles-salvage_gimball-icon.png'),
    (r'-v_salvage_reset_gimbal\|', 'vehicles-salvage_salvage-gimball-reset.png'),
    (r'-v_operator_mode_cycle_(back|forward)\|', 'vehicles-seat-operator-modes_cycle-operator-mode.png'),
    (r'refuel_operator_mode|operator_mode_refuel|\|[^|]*refuel', ''),
    (r'mfd.*target_status|\|MFD - Set Page - Target Status', 'vehicles-multi-fonction-displays-mfds_target.png'),
    (r'\|MFD Left$', 'vehicles-multi-fonction-displays-mfds_left.png'),
    (r'\|MFD Right$', 'vehicles-multi-fonction-displays-mfds_right.png'),
    (r'self_repair|\|[^|]*Self Repair', ''),

    # ---- docking, HUD, misc
    (r'\|Docking', 'flight-docking_dock-icon.png'),
    (r'\|Toggle Docking Camera', 'flight-docking_docking-camera-icon.png'),
    (r'\|Scoreboard', 'flight-hud_score.png'),
    (r'hmd_recenter|\|\[Experimental\] VR - Recenter', 'head-tracking-voip-foip_head-tracking-recenter.png'),
    (r'\|\[Experimental\] VR', ''),
    (r'^player-attack1\|', 'general-ui-fpshoot.png'),
    (r'^default-notification_decline\|', 'social-general_reject.png'),
    (r'^player_choice-pc_pit_flight_systems\|', 'general-ui-pilot.png'),
    (r'^player-melee_attack(light|heavy)', 'on-foot-all_melee.png'),

    # ---- wrong automatic matches, no good icon
    (r'offset', ''),                                  # "X Offset" -> X (Twitter) logo
    (r'zgt_launch\|', ''),                            # launch from surface -> "launch" emote
    (r'fixed_speed_(in|de)crement', ''),              # walking speed -> helmet / flight speed limiter
    (r'brake_on_idle', ''),                           # auto braking -> auto targeting
    (r'\|[^|]*PIT Category', None),                   # PIT categories: only the ones with a real icon (see below)
    (r'port_modification|weapon_stance|toggle_weapon_attachments|\|Weapon Stance|\|Looting - Toggle', ''),
    (r'^player-zoom\|', ''),
]

PIT_OK = re.compile(r'Remote Turret|Emotes|Weapon', re.I)


def expand(actions=None):
    """Turn RULES into the list the panel uses (special cases resolved to plain rules)."""
    out = []
    for pat, icon in RULES:
        if 'pin_index' in pat:
            for n in (1, 2, 3):
                out.append([r'-v_target_toggle_pin_index_%d_' % n, 'vehicles-targeting_pin0%d.png' % n])
            continue
        if 'PIT Category' in pat:
            # keep the automatic match only where it is right (remote turret, emotes, weapons)
            out.append([r'\|(?!.*(Remote Turret|Emotes|Weapon))[^|]*PIT Category', ''])
            continue
        out.append([pat, icon])
    return out


def main():
    root = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'starcitizen')
    icon_dir = os.path.join(root, 'Icons')
    rules = expand()
    missing = [i for _, i in rules if i and not os.path.exists(os.path.join(icon_dir, i))]
    if missing:
        sys.exit('missing icons: %s' % missing)
    for p, _ in rules:
        re.compile(p)

    data_js = os.path.join(root, 'PropertyInspector', 'StarCitizen', 'icondata.js')
    s = open(data_js, encoding='utf-8').read()
    s = re.sub(r'\nwindow\.SC_ICON_RULES = .*?;\n', '\n', s, flags=re.S)
    s = s.rstrip('\n') + '\nwindow.SC_ICON_RULES = ' + json.dumps(rules) + ';\n'
    open(data_js, 'w', encoding='utf-8', newline='\n').write(s)
    print('%d rules written to icondata.js' % len(rules))

    if len(sys.argv) > 1:
        txt = open(sys.argv[1], encoding='utf-8').read()
        acts = json.loads(re.search(r'window.SC_ACTIONS = (\[.*?\]);\n', txt, re.S).group(1))
        comp = [(re.compile(p, re.I), i) for p, i in rules]
        used = set()
        for a in acts:
            key = a['id'] + '|' + a['label'].replace('\n', ' ')
            for k, (rx, icon) in enumerate(comp):
                if rx.search(key):
                    used.add(k)
                    print('%-55s %-45s -> %s' % (a['id'][:55], a['label'][:45].replace('\n', ' '), icon or '(none)'))
                    break
        unused = [rules[k][0] for k in range(len(rules)) if k not in used]
        if unused:
            print('\nrules that match nothing in this game version:', unused)


if __name__ == '__main__':
    main()
