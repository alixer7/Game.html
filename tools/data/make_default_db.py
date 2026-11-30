#!/usr/bin/env python3
"""Builds a small database.sqlite with the schema the game queries (leagues, teams, players).

Used by the tests and by the Unity project until the original League Soccer database is imported. The teams and
players are fictional; every value is generated deterministically from fixed seeds.

usage: make_default_db.py <output path>
"""

import os
import random
import sqlite3
import sys

STATS = [
    "physical_balance", "physical_reaction", "physical_acceleration", "physical_velocity", "physical_stamina",
    "physical_agility", "physical_shotpower",
    "technical_standingtackle", "technical_slidingtackle", "technical_ballcontrol", "technical_dribble",
    "technical_shortpass", "technical_highpass", "technical_header", "technical_shot", "technical_volley",
    "mental_calmness", "mental_workrate", "mental_resilience", "mental_defensivepositioning",
    "mental_offensivepositioning", "mental_vision",
]

# 4-4-2; x: -1 (own goal) .. 1 (opponent goal), y: -1 .. 1
FORMATION_442 = [
    ("GK", -1.0, 0.0), ("LB", -0.6, 0.75), ("CB", -0.75, 0.25), ("CB", -0.75, -0.25), ("RB", -0.6, -0.75),
    ("LM", 0.0, 0.8), ("CM", -0.15, 0.25), ("CM", -0.15, -0.25), ("RM", 0.0, -0.8),
    ("CF", 0.65, 0.2), ("CF", 0.65, -0.2),
]
# 4-3-3
FORMATION_433 = [
    ("GK", -1.0, 0.0), ("LB", -0.6, 0.75), ("CB", -0.75, 0.25), ("CB", -0.75, -0.25), ("RB", -0.6, -0.75),
    ("DM", -0.35, 0.0), ("CM", -0.05, 0.35), ("CM", -0.05, -0.35),
    ("LM", 0.55, 0.7), ("CF", 0.7, 0.0), ("RM", 0.55, -0.7),
]

TACTICS = {
    "position_offense_depth_factor": 0.5, "position_defense_depth_factor": 0.5,
    "position_offense_width_factor": 0.5, "position_defense_width_factor": 0.5,
    "position_offense_midfieldfocus": 0.5, "position_defense_midfieldfocus": 0.5,
    "position_offense_sidefocus_strength": 0.5, "position_defense_sidefocus_strength": 0.5,
    "position_offense_microfocus_strength": 0.5, "position_defense_microfocus_strength": 0.5,
    "dribble_offensiveness": 0.5, "dribble_centermagnet": 0.5,
}

# name, short name, color1, color2, formation, base stat
TEAMS = [
    ("Northbridge FC", "NBR", "220, 30, 40", "255, 255, 255", FORMATION_442, 0.70),
    ("Harbor City", "HBC", "30, 70, 200", "255, 255, 255", FORMATION_433, 0.68),
    ("Red Valley", "RVA", "180, 20, 20", "20, 20, 20", FORMATION_442, 0.66),
    ("Blue Lake United", "BLU", "40, 150, 220", "250, 220, 40", FORMATION_433, 0.72),
]

FIRST_NAMES = ["Adam", "Bram", "Carlos", "Daan", "Eli", "Femi", "Goran", "Hugo", "Ivo", "Jonas", "Kai", "Luca",
               "Malik", "Nico", "Omar", "Pieter", "Quinn", "Rafa", "Sami", "Tomas", "Umar", "Victor", "Wim", "Yusuf"]
LAST_NAMES = ["Abbing", "Brouwer", "Castro", "Dekker", "Eriksen", "Faber", "Gomes", "Hendriks", "Ilic", "Jansen",
              "Kovac", "Lindqvist", "Mertens", "Nunes", "Okafor", "Petrov", "Quist", "Rossi", "Silva", "Tahiri",
              "Ueda", "Vermeer", "Weber", "Yilmaz", "Zanetti"]
HAIRSTYLES = ["bald", "short01", "short02", "medium01", "medium02", "long01", "long02"]
HAIRCOLORS = ["black", "darkblonde", "blonde", "brown"]  # media/objects/players/textures/hair

# stat emphasis per role (added to a common base)
ROLE_FOCUS = {
    "GK": ["physical_reaction", "physical_agility", "mental_defensivepositioning", "mental_calmness"],
    "CB": ["technical_standingtackle", "technical_slidingtackle", "technical_header", "physical_balance",
           "mental_defensivepositioning"],
    "LB": ["physical_velocity", "physical_stamina", "technical_standingtackle", "mental_defensivepositioning"],
    "RB": ["physical_velocity", "physical_stamina", "technical_standingtackle", "mental_defensivepositioning"],
    "DM": ["technical_standingtackle", "technical_shortpass", "mental_workrate", "mental_defensivepositioning"],
    "CM": ["technical_shortpass", "technical_highpass", "mental_vision", "physical_stamina"],
    "LM": ["physical_velocity", "technical_dribble", "technical_highpass", "physical_acceleration"],
    "RM": ["physical_velocity", "technical_dribble", "technical_highpass", "physical_acceleration"],
    "AM": ["technical_dribble", "technical_ballcontrol", "mental_vision", "technical_shot"],
    "CF": ["technical_shot", "technical_volley", "technical_header", "mental_offensivepositioning",
           "physical_shotpower"],
}


def profile_xml(rng, role):
    parts = []
    for stat in STATS:
        value = 0.45 + rng.random() * 0.2
        if stat in ROLE_FOCUS[role]:
            value += 0.25
        parts.append("<%s>%.2f</%s>" % (stat, min(value, 1.0), stat))
    return "".join(parts)


def formation_xml(formation):
    return "".join("<p%d><position>%.2f, %.2f, 0</position><role>%s</role></p%d>" % (i + 1, x, y, role, i + 1)
                   for i, (role, x, y) in enumerate(formation))


def tactics_xml():
    return "".join("<%s>%.2f</%s>" % (k, v, k) for k, v in TACTICS.items())


def main():
    out = sys.argv[1]
    if os.path.exists(out):
        os.remove(out)
    os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True)
    db = sqlite3.connect(out)
    c = db.cursor()
    c.execute("create table leagues (id integer primary key, name text, logo_url text)")
    c.execute("create table teams (id integer primary key, league_id integer, name text, shortname text, "
              "logo_url text, kit_url text, formation_xml text, formation_factory_xml text, tactics_xml text, "
              "tactics_factory_xml text, color1 text, color2 text)")
    c.execute("create table players (id integer primary key, team_id integer, nationalteam_id integer, "
              "formationorder integer, nationalformationorder integer, firstname text, lastname text, role text, "
              "base_stat real, profile_xml text, age integer, skincolor integer, hairstyle text, haircolor text, "
              "height real)")
    c.execute("insert into leagues values (1, 'Default League', '')")

    player_id = 1
    for t, (name, short, color1, color2, formation, base) in enumerate(TEAMS):
        team_id = t + 1
        fxml = formation_xml(formation)
        c.execute("insert into teams values (?, 1, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                  (team_id, name, short, "images_teams/%d_logo.png" % team_id, "images_teams/%d" % team_id,
                   fxml, fxml, tactics_xml(), tactics_xml(), color1, color2))
        rng = random.Random(1000 + team_id)
        roles = [r for r, _, _ in formation] + ["GK", "CB", "CM", "CF", "RM"]  # 11 starters + 5 substitutes
        for order, role in enumerate(roles):
            c.execute("insert into players values (?, ?, 0, ?, 0, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                      (player_id, team_id, order, rng.choice(FIRST_NAMES), rng.choice(LAST_NAMES), role,
                       round(base + rng.uniform(-0.05, 0.05), 2), profile_xml(rng, role), rng.randint(19, 33),
                       rng.randint(1, 4), rng.choice(HAIRSTYLES), rng.choice(HAIRCOLORS),
                       round(rng.uniform(1.70, 1.92), 2)))
            player_id += 1

    db.commit()
    db.close()


if __name__ == "__main__":
    main()
