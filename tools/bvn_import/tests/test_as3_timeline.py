"""Unit tests for DoSWF deobfuscation and AS3 timeline parser."""

from __future__ import annotations

import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import as3_timeline


def test_strip_doswf_push_pop_fifo():
    code = """
    §§push(this.$assisterCtrler.getOwner().getBuffCtrl());
    §§push(2.5);
    §§push(6);
    if(!(-62 + -62))
    {
        var _temp_1:* = 12 + 12;
        var _temp_2:* = _temp_1 << _temp_1;
        switch(19) { }
    }
    §§pop().speedUp(§§pop(), §§pop());
    """
    ast = as3_timeline.parse_as3_block(code)
    assert len(ast) == 1
    call = ast[0]
    assert call["type"] == "call"
    assert call["callee"]["property"] == "speedUp"
    args = [as3_timeline.eval_static_literal(a) for a in call["args"]]
    assert args == [2.5, 6]


def test_phantom_pop_and_unpopped_line():
    code = """
    this; //unpopped
    §§push(parent);
    if(!typeof (114 + 114))
    {
        if(90 + 90 < 91 + 91) { }
    }
    §§pop();
    §§pop().$mc_ctrler.idle();
    """
    ast = as3_timeline.parse_as3_block(code)
    assert len(ast) == 1
    assert ast[0]["type"] == "call"
    assert ast[0]["callee"]["property"] == "idle"
    assert ast[0]["callee"]["object"]["property"] == "$mc_ctrler"


def test_push_pop_inside_if_condition():
    code = """
    §§push(parent.$fighter_ctrler.getTargetState() == 21);
    if(!(-10 + 5))
    {
        var _temp_1:* = 4 ^ 2;
        if(!(_temp_1 / _temp_1)) {}
    }
    if(§§pop() || parent.$fighter_ctrler.getTargetState() == 20)
    {
        parent.$mc_ctrler.setZhao3("招3");
    }
    """
    ast = as3_timeline.parse_as3_block(code)
    assert len(ast) == 1
    if_node = ast[0]
    assert if_node["type"] == "if"
    assert if_node["cond"]["op"] == "||"
    assert if_node["then"][0]["callee"]["property"] == "setZhao3"


def test_bitwise_and_typeof_dead_branch_stripped():
    code = """
    if(-128 ^ -117) { }
    if(typeof ~-116) { }
    parent.$mc_ctrler.stop();
    """
    ast = as3_timeline.parse_as3_block(code)
    assert len(ast) == 1
    assert ast[0]["callee"]["property"] == "stop"


def test_fighter_main_mc_unquoted_and_quoted_keys():
    src = """
    package {
      public dynamic class main_mc {
        internal function frame2() : * {
          this.defineAction("k1", {power: 30, "hitType": 2, hitx: 4, hity: -3, hurtTime: 300, hurtType: 0, isBreakDef: false});
          this.$fighter_ctrler.speed = 9;
          this.$fighter_ctrler.defineHurtSound("snd_hurt1", "snd_hurt2");
        }
      }
    }
    """
    variants = as3_timeline.parse_main_mc_fighter(src)
    assert 2 in variants
    v = variants[2]
    assert v["props"]["speed"] == 9
    assert v["hits"]["k1"]["power"] == 30
    assert v["hits"]["k1"]["hity"] == -3
    assert v["sounds"]["defineHurtSound"] == ["snd_hurt1", "snd_hurt2"]


def test_assist_main_mc_parse():
    src = """
    package {
      public dynamic class main_mc {
        public function defineActions() : void {
          this.$assisterCtrler.defineAction("atm0", {"power": 50, "hitType": 6, "hitx": 8, "hity": -5, "hurtTime": 0, "hurtType": 1, "isBreakDef": false});
        }
        internal function frame15() : * {
          this.$assisterCtrler.effect.bisha(false);
        }
      }
    }
    """
    res = as3_timeline.parse_main_mc_assist(src)
    assert res["actions"]["atm0"]["power"] == 50
    assert 15 in res["timeline"]
    assert res["timeline"][15][0]["callee"]["property"] == "bisha"
