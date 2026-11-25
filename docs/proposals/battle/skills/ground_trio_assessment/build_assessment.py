"""Author-controlled arithmetic for a proposal, never a battle simulator."""
from pathlib import Path
import json
import math
import subprocess
import sys

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[4]
SKILL = ROOT / '.agents/skills/design-godot-skill'

def save(name, data):
    (HERE / name).write_text(json.dumps(data, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')

def rows(values, keys):
    return [dict(level=i, **dict(zip(keys, row))) for i, row in enumerate(values)]

models = {
    'obsidian_shards': {
        'title': '黑曜石碎群', 'ap': 2, 'radius': 1,
        'mastery_curve': [60, 90, 130, 180, 240, 320, 430],
        'direct_center': [2, 2, 2, 3, 3, 3, 4],
        'levels': rows([
            (3,60,4,80,140), (4,60,4,80,140), (4,55,4,80,140),
            (4,55,4,80,160), (4,55,5,80,160), (5,55,5,80,160),
            (5,55,5,40,160), (5,55,5,40,180),
        ], ['dice','mp','range','cooldown','ratio_percent']),
    },
    'rime_burst': {
        'title': '冻雾爆', 'ap': 2, 'radius': 1,
        'mastery_curve': [50, 75, 110, 155, 210, 285, 385],
        'direct_center': [2, 2, 2, 2, 2, 3, 3],
        'levels': rows([
            (2,50,4,120,40,1), (3,50,4,120,40,1), (3,45,4,120,40,1),
            (3,45,4,80,40,1), (3,45,5,80,40,1), (3,45,5,80,60,1),
            (3,40,5,80,60,1), (3,40,5,80,60,2),
        ], ['dice','mp','range','cooldown','duration','move_cost_delta']),
    },
    'sandstorm': {
        'title': '沙暴术', 'ap': 3,
        'mastery_curve': [70, 100, 150, 205, 275, 370, 500],
        'direct_center': [4, 4, 4, 4, 4, 6, 6],
        'levels': rows([
            (1,60,5,160,60,2), (1,55,5,160,60,2), (2,55,5,160,60,2),
            (2,55,6,160,60,2), (2,55,6,120,60,2), (2,55,6,120,80,2),
            (2,50,6,120,80,2), (2,50,6,120,80,3),
        ], ['dice','mp','range','cooldown','duration','radius']),
    },
}

for model in models.values():
    assert len(model['levels']) == 8 and len(model['mastery_curve']) == 7
    for before, after in zip(model['levels'], model['levels'][1:]):
        assert any(before[k] != after[k] for k in before if k != 'level'), 'empty upgrade'
        assert after['cooldown'] % 5 == 0 and after.get('duration', 0) % 5 == 0
save('parameters.json', {'status': 'proposed_not_implemented', 'models': models})

# baseline.json was frozen after the dated, scoped timing review in README.md.
# Never regenerate dependency fingerprints here: later source changes must fail
# the assessment's stale check until a reviewer checks the affected owners.
if not (HERE/'baseline.json').is_file():
    raise SystemExit('Missing reviewed local baseline; do not generate fingerprints automatically.')

cases=[]
def make_case(skill, level, suffix='center', interval=40, horizon=320,
              targets=3, armored=0, threats=3, p=.60, first=5, order='cast_first'):
    model=models[skill]; row=model['levels'][level]
    # Pure dice mean with failed saves and no defense, not formal damage output.
    damage=row['dice']*3.5*targets
    if skill=='obsidian_shards':
        damage += row['dice']*3.5*(row['ratio_percent']/100-1)*armored
    streams=[]
    if skill=='sandstorm':
        streams=[{'id':'eligible_ranged_attacks','count':threats,'interval_tu':40,
                  'first_event_tu':first,'marginal_per_event':{'damage_prevented_hp':(p-p*p)*10}}]
    case={
        'id':f'{skill}_l{level}_{suffix}', 'basis':'controlled_assumption', 'source_sha256':{},
        'assumptions':[
            'Proposed content, not current production definitions. No balance PASS.',
            'Immediate cast; at most one cast per activation; fixed 160 MP, no regeneration or other MP costs.',
            f'{targets} living targets with failed damage saves and no defenses, HP overflow, crits or existing marked. '
                '3.5 HP per D6 is dice arithmetic, not canonical damage.',
            f'Obsidian condition count is {armored}; setup AP/MP and status expiry are not included and must be assessed separately.',
            'Field coverage is a fixed-position upper bound. Rime movement utility is not converted to HP or denied AP.',
            f'Sand ranged rays all cross the field; {threats} enemies, ordinary independent D20, p={p}, '
                '10 HP on hit; no advantage, prior disadvantage, special dice, movement, dispel or deaths. '
                'Prevented HP is a toy counterfactual, not battle replay.',
            'No interruption, temporal stasis, acceleration, field replacement at different locations or friendly fire in the arithmetic tool.',
        ],
        'duration_tu':row.get('duration',0),'cooldown_tu':row['cooldown'],
        'costs':{'ap':model['ap'],'mp':row['mp'],'stamina':0,'aura':0},
        'scenario':{'horizon_tu':horizon,'caster_interval_tu':interval,'ap_per_activation':3,
                    'resource_budget':{'mp':160,'stamina':0,'aura':0},
                    'reference_action_damage_hp':6,'alternative_damage_per_ap':6,'same_tu_order':order},
        'on_cast':{'damage_dealt_hp':damage},'streams':streams,
    }
    cases.append(case)

for skill in models:
    for level in range(8): make_case(skill,level)
for level in range(8): make_case('obsidian_shards',level,'all_armor_break',armored=3)
for skill in models:
    for interval in (20,30):
        for horizon in (80,160,320):
            make_case(skill,7,f't{interval}_h{horizon}',interval=interval,horizon=horizon)
for level in (0,5,7):
    make_case('obsidian_shards',level,'one_armor_break',armored=1)
    make_case('sandstorm',level,'one_ranged_enemy',targets=1,threats=1)
for p in (.35,.85): make_case('sandstorm',7,f'hit{int(p*100)}',p=p)
for order in ('cast_first','threat_first'):
    make_case('sandstorm',7,f'late_phase_{order}',first=40,order=order)
save('input.json', {'schema_version':1,'cases':cases})

def pace(curve, frequencies, rating, start=0, end=5):
    level=start; progress=0; battles=0
    while level<end:
        gain=frequencies[level]+rating
        if gain<=0:return None
        battles+=1;progress+=gain
        while level<end and progress>=curve[level]:
            progress-=curve[level];level+=1
    return battles

growth={}
for skill,model in models.items():
    curve=model['mastery_curve']; cumulative=[];total=0
    for value in curve:total+=value;cumulative.append(total)
    low=1 if skill=='rime_burst' else 2
    high={'obsidian_shards':6,'rime_burst':5,'sandstorm':10}[skill]
    growth[skill]={
        'cumulative':cumulative,
        'center_direct_by_current_level':model['direct_center'], 'center_rating':4,
        'center_battles_0_to_5':pace(curve,model['direct_center'],4),
        'center_extra_battles_5_to_7_after_promotion':pace(curve,model['direct_center'],4,5,7),
        'low_direct':low,'low_rating':2,'low_battles_0_to_5':pace(curve,[low]*7,2),
        'high_direct':high,'high_rating':6,'high_battles_0_to_5':pace(curve,[high]*7,6),
        'center_without_rating_battles_0_to_5':pace(curve,model['direct_center'],0),
        'policy':'Stage frequencies are assumptions; overflow is retained only between uncapped levels; reaching the effective cap clears current mastery, with no stockpiling at level 5; promotion wait excluded; no training/quest points assumed.'
    }
save('mastery.json',growth)
result=subprocess.run([sys.executable,str(SKILL/'scripts/assess_skill_power.py'),str(HERE/'input.json'),
                       '--baseline',str(HERE/'baseline.json'),'--repo-root',str(ROOT),
                       '--output',str(HERE/'result.json')])
if result.returncode:sys.exit(result.returncode)
print(json.dumps({'cases':len(cases),'mastery':growth},ensure_ascii=False,indent=2))
