#!/usr/bin/env python3
"""commander.py <directives.json> [--turns <n>]: plays the seat's turns by the rules a session wrote down for it (#2187).

The session decides: which nations to break and in what order, what to recruit, how strong a stack must be, when to cross the sea. It
writes that into the directives file, runs some turns, reads the summary, and changes the directives. This file only carries them out,
turn after turn, with the seat's own MCP reads and orders. It knows the public rules (docs/strategy) and nothing the seat cannot read.
"""
import heapq, json, os, sys, time
import mcp

NEAR = [(dx, dy) for dx in (-1, 0, 1) for dy in (-1, 0, 1) if dx or dy]
DEFAULTS = {
    "tax": "auto", "tax_high": 40, "tax_low": 10, "tax_unity": 760, "weak_loyalty": 38, "weak_cities": 3, "plan": ["archers"], "full": 20, "march": 16, "minimum_strength": 40000, "treasury_floor": 0,
    "margin": 1.1, "attack_ratio": 1.9, "hunt": 3.0, "hold_unity": 740, "hunt_turns": 5, "hunt_focus": 2, "capital": 1.5, "heavy": 0, "shop_below": 14, "shop_distance": 14, "shop_small": 9, "shop_far": 32, "shop_least": 300, "flush": 0, "trains": True, "train_units": 10, "guard_tiles": 25, "guard_field": 20000, "batches": [], "main": [], "batter": [], "local": False, "gather_tiles": 45, "wall_unity": 415, "muster": None, "break_order": [], "rich": 4000,
    "rich_plan": ["heavy_infantry", "archers"], "avoid_ratio": 0.85, "avoid_tiles": 11, "jackpot": 9, "focus": [], "spare": [], "recruit_at": [], "fortify": [], "max_stacks": 12,
    "bridges": [], "phases": [], "trade": True, "accept_peace": True, "peace_weight": 0.6, "recruit": True, "mercenaries": True, "mercenary_reserve": 1000,
}


def cheb(a, b):
    return max(abs(a[0] - b[0]), abs(a[1] - b[1]))


class Commander:
    def __init__(self, path):
        self.path = path
        data = json.loads(json.load(open(os.environ["IC2_MAP_CACHE"]))["contents"][0]["text"])
        self.rows = data["rows"]
        self.h, self.w = len(self.rows), len(self.rows[0])
        names = dict(entry.split(" ", 1) for entry in data["legend"])
        self.cost = {s: 4 if "river" in n or "mount" in n else 2 if "forest" in n else 3 if "rough" in n else 1 for s, n in names.items()}
        self.sea = {s for s, n in names.items() if "sea" in n}
        self.state = os.environ["IC2_SEAT_TOKEN_FILE"] + ".commander.json"
        self.kept = json.load(open(self.state)) if os.path.exists(self.state) else {"cities": {}, "seq": None, "named": 0}
        self.kept.setdefault("following", [])
        self.kept.setdefault("goals", {})
        self.fields = {}
        self.landset = {(x, y) for y in range(self.h) for x in range(self.w) if self.rows[y][x] not in self.sea}
        self.landmass = {}

    # ---- reads -------------------------------------------------------------------------------------------------------------------
    def read(self, tool, **arguments):
        data = mcp.call(tool, arguments)[0]
        if isinstance(data, dict) and "code" in data and "message" in data and len(data) == 2:
            raise RuntimeError("%s: %s" % (tool, data))
        return data

    def order(self, tool, **arguments):
        self.count += 1
        arguments["request_id"] = "t%03d-%03d" % (self.turn, self.count)
        while mcp.orders_in_log().get(arguments["request_id"]):
            self.count += 1
            arguments["request_id"] = "t%03d-%03d" % (self.turn, self.count)
        result = mcp.order(tool, arguments)[0]
        if "accepted" not in result:
            raise RuntimeError("%s %s: %s" % (tool, arguments, result))
        if not result["accepted"]:
            self.refused.append((tool, result["code"]))
        return result

    def verb(self, tool, verb, **arguments):
        return self.order(tool, verb=verb, arguments=arguments)

    def refresh_cities(self):
        since = {} if self.kept["seq"] is None else {"changed_since_seq": self.kept["seq"]}
        table = self.read("list_cities", compact=True, **since)
        names = table["columns"].split(",")
        for row in table["rows"]:
            values = dict(zip(names, row.split(",")))
            self.kept["cities"][values["id"]] = {k: v if k in ("id", "owner") else int(v or 0) for k, v in values.items()}
        self.kept["seq"] = table["seq"]
        self.cities = self.kept["cities"]
        self.at = {(c["x"], c["y"]): c for c in self.cities.values()}

    def refresh_armies(self):
        self.armies = {a["id"]: a for a in self.read("list_armies")["armies"]}

    def mine(self):
        return [a for a in self.armies.values() if a["nation"] == self.me and not a["aboard"]]

    # ---- the map -----------------------------------------------------------------------------------------------------------------
    def land(self, x, y):
        return 0 <= x < self.w and 0 <= y < self.h and self.rows[y][x] not in self.sea

    def field(self, goal):
        """Move cost from every land tile to a tile beside the goal."""
        if goal not in self.fields:
            dist, queue = {}, []
            for dx, dy in NEAR:
                p = (goal[0] + dx, goal[1] + dy)
                if self.land(*p) and p not in self.at:
                    dist[p] = 0
                    queue.append((0, p))
            heapq.heapify(queue)
            while queue:
                d, p = heapq.heappop(queue)
                if d > dist[p]:
                    continue
                step = d + self.cost[self.rows[p[1]][p[0]]]
                for dx, dy in NEAR:
                    n = (p[0] + dx, p[1] + dy)
                    if n in self.landset and n not in self.at and step < dist.get(n, 1 << 30):
                        dist[n] = step
                        heapq.heappush(queue, (step, n))
            self.fields[goal] = dist
        return self.fields[goal]

    def around(self, here):
        """Move cost from here to every land tile: one search serves the choice among all targets."""
        dist, queue = {here: 0}, [(0, here)]
        land, at, cost, rows = self.landset, self.at, self.cost, self.rows
        while queue:
            d, p = heapq.heappop(queue)
            if d > dist[p] or d > 260:
                continue
            for dx, dy in NEAR:
                n = (p[0] + dx, p[1] + dy)
                if n in land and n not in at:
                    step = d + cost[rows[n[1]][n[0]]]
                    if step < dist.get(n, 1 << 30):
                        dist[n] = step
                        heapq.heappush(queue, (step, n))
        return dist

    def beside(self, dist, spot):
        return min((dist[p] for p in ((spot[0] + dx, spot[1] + dy) for dx, dy in NEAR) if p in dist), default=None)

    def tiles(self, army):
        plan = self.read("plan_moves", unit_id=army["id"], compact=True)
        rows = (plan["value"] or {}).get("rows") or []
        found = {(army["x"], army["y"]): 0}
        for row in rows:
            y, rest = row.split(": ")
            for tile in rest.split(" "):
                x, cost = tile.split("/")
                found[(int(x), int(y))] = int(cost)
        return found

    # ---- judgement ---------------------------------------------------------------------------------------------------------------
    def hostile(self, nation):
        return self.relation.get(nation) == "war"

    def threat(self, tile, army):
        """The strongest hostile army that can reach the tile next turn and is not clearly weaker than this one."""
        worst = 0
        for other in self.armies.values():
            if self.hostile(other["nation"]) and not other["aboard"] and cheb(tile, (other["x"], other["y"])) <= self.d["avoid_tiles"]:
                if other["fieldStrength"] > army["fieldStrength"] * self.d["avoid_ratio"]:
                    worst = max(worst, other["fieldStrength"])
        return worst

    def value(self, city, strength):
        """How many cities its fall should bring, by the public capture rules."""
        owner = self.nations[city["owner"]]
        held = [c for c in self.cities.values() if c["owner"] == city["owner"]]
        left = len(held) - 1
        if city["capital"]:
            if owner["unity"] - 15 <= 400 or left <= 6 or all(cheb((c["x"], c["y"]), (city["x"], city["y"])) <= 10 for c in held):
                return len(held)
        elif left < 6:
            return len(held)
        fall = 0
        if owner["unity"] - 15 < 650:
            fall = sum(1 for c in held if c is not city and not c["capital"] and c["loyalty"] < 65 and c["defenceStrength"] < strength
                       and cheb((c["x"], c["y"]), (city["x"], city["y"])) < 9)
        return 1 + fall + (self.d["capital"] if city["capital"] else 0)

    def is_train(self, army):
        """A siege train: nearly all archers, whose strength against a city is out of proportion to what it costs."""
        return self.d["trains"] and army["units"] >= self.d["train_units"] and army["siegeStrength"] >= 5.5 * army["fieldStrength"]

    def capital_of(self, nation):
        return next((c for c in self.cities.values() if c["capital"] and c["owner"] == nation), None)

    def batter(self, army, reach):
        """Even a failed assault wears a city's loyalty, walls and people down by a twentieth. While a siege train stands before a capital
        that must fall, every other army near it assaults first, the weakest first, and the train goes in last."""
        for name in self.besieged:
            city = self.cities[name]
            goal = (city["x"], city["y"])
            ready = [(cost, tile) for tile, cost in reach.items() if cheb(tile, goal) == 1 and cost < army["moves"] and not self.threat(tile, army)]
            if city["owner"] != self.me and ready and army["units"] >= 1:
                self.go(army, min(ready)[1])
                if self.order("attack", attacker_id=army["id"], target_id=name)["accepted"]:
                    self.sieges += 1
                    self.refresh_cities()
                    self.refresh_armies()
                    self.log("  %s (%d) battered %s, now %d" % (army["id"], army["siegeStrength"], name, self.cities[name]["defenceStrength"]))
                return True
        return False

    def last_wall(self):
        """A capital whose fall ends its nation (unity at most 415), of a nation the directives let us batter: all stacks gather there."""
        for nation in self.d["batter"]:
            capital = self.capital_of(nation)
            if capital and self.hostile(nation) and self.nations[nation]["unity"] <= self.d["wall_unity"]:
                near = [a for a in self.mine() if a["siegeStrength"] >= 40000 and cheb((a["x"], a["y"]), (capital["x"], capital["y"])) <= self.d["gather_tiles"]
                        and (a["x"], a["y"]) in self.field((capital["x"], capital["y"]))]
                if len(near) >= 3:
                    return capital["id"]
        return None

    def rested(self, army):
        """Its strength against a city once it is supplied and rested: morale rises by one a turn up to 70."""
        return army["siegeStrength"] * 70 // max(1, army["morale"])

    def assign_trains(self):
        """Each siege train gets one nation from directives.break_order, the first that no other train has and that still stands."""
        given = self.kept.setdefault("train_nation", {})
        trains = sorted((a for a in self.mine() if self.is_train(a)), key=lambda a: (a["id"] not in given, a["id"]))
        alive = [n for n in self.d["break_order"] if n in self.nations and self.nations[n]["cities"] > 0 and self.capital_of(n)]
        self.kept["train_nation"] = kept = {}
        for army in trains:
            old = given.get(army["id"])
            dist = self.around((army["x"], army["y"]))
            free = [n for n in alive if n not in kept.values()]
            strong = [n for n in free if self.capital_of(n)["defenceStrength"] * (0.75 if n in self.d["batter"] else 1.04) < self.rested(army)]
            here = [n for n in strong if self.beside(dist, (self.capital_of(n)["x"], self.capital_of(n)["y"])) is not None]
            stay = old in free and self.capital_of(old)["defenceStrength"] * 0.65 < self.rested(army) \
                and self.beside(dist, (self.capital_of(old)["x"], self.capital_of(old)["y"])) is not None
            choice = old if stay else (here or strong or free or [None])[0]
            if choice:
                kept[army["id"]] = choice
                capital = self.capital_of(choice)
                self.kept["goals"][army["id"]] = capital["id"]
                if choice not in here and choice in strong:
                    self.overseas.add(army["id"])

    def targets(self, army):
        found = []
        train = self.is_train(army)
        self.homes = [(c["x"], c["y"]) for c in self.cities.values() if c["owner"] == self.me]
        ward = None  # the train this army guards
        if self.d["trains"] and not train:
            wards = [a for a in self.mine() if self.is_train(a) and cheb((a["x"], a["y"]), (army["x"], army["y"])) <= self.d["guard_tiles"]
                     and self.guarded.get(a["id"], army["id"]) == army["id"]]
            if wards and army["fieldStrength"] >= self.d["guard_field"]:
                ward = min(wards, key=lambda a: cheb((a["x"], a["y"]), (army["x"], army["y"])))
                self.guarded[ward["id"]] = army["id"]
        here = (army["x"], army["y"])
        moves = max(4, 10 - min(5, army["troops"] // 20000))
        strength = army["siegeStrength"]
        dist = self.around(here)
        # The main effort of this army: the first nation of the list that still stands and that it can march to.
        self.main = next((n for n in self.d["main"] if self.nations.get(n, {}).get("cities", 0) > 0 and any(
            c["owner"] == n and self.beside(dist, (c["x"], c["y"])) is not None for c in self.cities.values())), None)
        for city in self.cities.values():
            if city["owner"] == self.me or city["owner"] in self.d["spare"]:
                continue
            mark = train and city["capital"] and self.kept.get("train_nation", {}).get(army["id"]) == city["owner"]
            wall = city["id"] == self.gather and strength >= 40000
            if wall or mark and city["owner"] in self.d["batter"]:
                pass
            elif city["defenceStrength"] * (1.04 if mark else self.d["margin"]) >= (self.rested(army) if mark else strength):
                continue
            if city["owner"] not in self.nations or cheb(here, (city["x"], city["y"])) > 90:
                continue
            distance = self.beside(dist, (city["x"], city["y"]))
            if distance is None:
                continue
            turns = 1 + max(0, distance - max(0, army["moves"] - 1)) / (moves * 0.8)
            weight = 1.0 if self.hostile(city["owner"]) else self.d["peace_weight"]
            if train:
                nation = self.kept.get("train_nation", {}).get(army["id"])
                weight = 100 if city["capital"] and city["owner"] == nation else 1 if turns <= 1 else 0.01
            elif ward is not None:
                goal = self.cities.get(self.kept["goals"].get(ward["id"], ""))
                near = min(cheb((city["x"], city["y"]), (ward["x"], ward["y"])), 99 if goal is None else cheb((city["x"], city["y"]), (goal["x"], goal["y"])))
                weight *= 1.5 if near <= 6 else 0.15
            if city["owner"] in self.d["focus"]:
                weight *= 3.0 / (1 + self.d["focus"].index(city["owner"]))
            if self.main and city["owner"] != self.main and army["fieldStrength"] >= self.d["guard_field"]:
                weight *= 0.03 if turns > 1 else 0.3
            if wall and cheb(here, (city["x"], city["y"])) <= self.d["gather_tiles"]:
                found.append((200 / turns, city["id"], turns))
                continue
            if self.d["local"] and not (train and weight >= 100):  # one connected front: near targets, beside what is already ours
                beside_ours = sum(1 for h in self.homes if cheb(h, (city["x"], city["y"])) <= 7)
                weight *= (1.0 if beside_ours >= 2 else 0.35) / turns ** 0.7
            found.append((weight * self.value(city, strength) / turns, city["id"], turns))
        if self.own["nation"]["unity"] < self.d["hold_unity"]:
            # Below 650 every enemy siege turns our own towns against us. Hold what is ours and take back what lies among it.
            home = [(c["x"], c["y"]) for c in self.cities.values() if c["owner"] == self.me]
            for index, (score, name, turns) in enumerate(found):
                spot = (self.cities[name]["x"], self.cities[name]["y"])
                if score < 50 and sum(1 for h in home if cheb(h, spot) <= 7) < 3:
                    found[index] = (score * 0.1, name, turns)
        for other in self.armies.values():  # an enemy army loose among our cities costs one or two of them a turn
            if not self.hostile(other["nation"]) or other["aboard"] or army["fieldStrength"] < other["fieldStrength"] * self.d["attack_ratio"]:
                continue
            spot = (other["x"], other["y"])
            near = sum(1 for c in self.cities.values() if c["owner"] == self.me and cheb((c["x"], c["y"]), spot) <= 8)
            if ward is not None:
                goal = self.cities.get(self.kept["goals"].get(ward["id"], ""))
                if min(cheb(spot, (ward["x"], ward["y"])), 99 if goal is None else cheb(spot, (goal["x"], goal["y"]))) <= 12:
                    near = 12
            distance = self.beside(dist, spot)
            if distance is not None and (near or other["nation"] in self.d["focus"][:2] or other["nation"] == self.main):
                turns = 1 + max(0, distance - max(0, army["moves"] - 1)) / (moves * 0.8)
                if turns <= self.d["hunt_turns"]:
                    found.append((self.d["hunt"] * max(near if near == 12 else min(near, 4), self.d["hunt_focus"] if other["nation"] in self.d["focus"][:2] or other["nation"] == self.main else 0) / turns, "army:" + other["id"], turns))
        return sorted(found, reverse=True)

    # ---- the turn ----------------------------------------------------------------------------------------------------------------
    def open_turn(self):
        self.status = self.read("get_status")
        self.me = self.status["you"]["nationId"]
        self.turn = self.status["calendar"]["turnIndex"]
        self.count, self.refused = 0, []
        self.d = dict(DEFAULTS, **json.load(open(self.path)))
        self.nations = {n["id"]: n for n in self.read("list_nations")["nations"]}
        self.relation = {n["id"]: n["relationToYou"] for n in self.nations.values()}
        self.own = self.read("get_nation", nation=self.me)
        self.offers, self.hired = self.own["mercenaries"], 0
        self.refresh_cities()
        self.refresh_armies()
        self.treasury = self.own["nation"]["treasury"]
        self.phase()
        history = self.kept.setdefault("directives", [])  # every change the session made, with the turn it took effect
        given = json.load(open(self.path))
        if not history or history[-1]["directives"] != given:
            history.append({"turn": self.turn, "directives": given})

    def phase(self):
        """directives.phases = [{"when": {...}, "set": {...}}]: each phase starts once, after the one before it, when one of its
        conditions holds, and its directives stay. Conditions: "turn", "men", "cities" (at least), "gone" (every nation listed has at
        most "left" cities, default 0)."""
        phases, done = self.d.get("phases", []), self.kept.get("phase", 0)
        men = sum(a["troops"] for a in self.mine())
        if done < len(phases):
            when = phases[done]["when"]
            if self.turn >= when.get("turn", 1 << 30) or men >= when.get("men", 1 << 30) or len([c for c in self.cities.values() if c["owner"] == self.me]) >= when.get("cities", 1 << 30) \
                    or when.get("gone") and all(self.nations.get(n, {}).get("cities", 0) <= when.get("left", 0) for n in when["gone"]):
                done += 1
                self.log("  phase %d starts" % done)
        self.kept["phase"] = done
        for phase in phases[:done]:
            self.d.update(phase["set"])

    def net(self):
        o = self.own
        return o["taxIncome"] + o["taxBaseQuarterShare"] + o["tradeIncome"] - o["cityAndWealthUpkeep"] - o["recruitmentSlotUpkeep"] \
            - o["regularsUpkeep"] - o["mercenariesPay"] - o["shipUpkeep"]

    def solvency(self):
        """A seat below its debt limit falls. When the next quarters lead there, the least useful army is sent home."""
        if self.treasury + 2 * self.net() > -0.9 * self.own["debtLimit"] or self.treasury > -0.6 * self.own["debtLimit"]:
            return
        idle = [a for a in self.mine() if not self.is_train(a) and a["troops"] >= 5000]
        if len(idle) > 4:
            army = min(idle, key=lambda a: a["fieldStrength"] / a["troops"])
            if self.verb("army_order", "disband-army", army_id=army["id"])["accepted"]:
                self.log("  %s (%d men) sent home: treasury %d, net %d a quarter" % (army["id"], army["troops"], self.treasury, self.net()))
                self.refresh_armies()

    def diplomacy(self):
        for decision in self.status["decisions"]:
            if decision["kind"] == "peace_treaty":
                self.verb("diplomacy_order", "peace-yes" if self.d["accept_peace"] and not set(decision["id"].split(":")) & set(self.d["focus"]) else "peace-no")
            else:
                good = "trade" in decision["text"] or ("peace" in decision["text"] and self.d["accept_peace"])
                self.verb("diplomacy_order", "accept-offer" if good and decision["id"] not in self.d["focus"] else "decline-offer")
        rate = self.d["tax"]
        if rate == "auto":  # Money while the empire is firm; below 11 percent loyalty only rises.
            weak = sum(1 for c in self.cities.values() if c["owner"] == self.me and c["loyalty"] < self.d["weak_loyalty"])
            firm = self.own["nation"]["unity"] >= self.d["tax_unity"] and weak <= self.d["weak_cities"]
            firm = firm or self.treasury < -0.6 * self.own["debtLimit"] and self.net() < 0 and self.own["nation"]["unity"] >= 700
            rate = self.d["tax_high"] if firm else self.d["tax_low"]
        if self.own["taxRatePercent"] != rate:
            self.order("set_tax", rate=rate)
        if self.d["trade"] and self.turn % 6 == 0:
            partners = [n for n, r in self.relation.items() if r in ("trade", "alliance")]
            for nation in sorted(self.nations.values(), key=lambda n: -n["cities"]):
                if len(partners) >= 3:
                    break
                if self.relation.get(nation["id"]) == "peace" and nation["id"] not in self.d["focus"] and not nation["eliminated"]:
                    if self.verb("diplomacy_order", "propose-trade", nation_id=nation["id"])["accepted"]:
                        partners.append(nation["id"])
                    elif self.refused[-1][1].endswith("cap-reached"):
                        break

    def mobilize(self):
        """Every ready slot becomes a unit, last slot first so that the numbers of the others stay."""
        for slot in reversed(self.own["training"]):
            if slot["ready"]:
                self.kept["named"] += 1
                if not self.verb("recruitment_order", "mobilize", slot=slot["slotIndex"], new_army_id="s%d" % self.kept["named"])["accepted"]:
                    self.kept["named"] -= 1

    def recruit_cities(self):
        fit = [c for c in self.cities.values() if c["owner"] == self.me and (c["fortificationCode"] >= 75 or c["id"] == self.own["capitalCityId"])]
        chosen = [c for name in self.d["recruit_at"] for c in fit if c["id"] == name]
        return chosen or [c for c in fit if c["id"] == self.own["capitalCityId"]] or fit

    def recruit(self):
        places = self.recruit_cities()
        if not self.d["recruit"] or not places:
            return
        free = 40 - len(self.read("get_nation", nation=self.me, include_mercenaries=False)["training"])
        price = {"archers": 4, "light_infantry": 2, "heavy_infantry": 20, "light_cavalry": 15, "heavy_cavalry": 30}
        size = {"archers": 3500, "light_infantry": 15000, "heavy_infantry": 6000, "light_cavalry": 7000, "heavy_cavalry": 2500}
        # Every order costs the same share of mobilization, so with money in hand the largest units are the best use of it.
        plan = self.d["rich_plan"] if self.treasury > self.d["rich"] else self.d["plan"]
        money = self.read("get_status")["you"]["treasury"]
        for index in range(free):
            number = self.kept.setdefault("recruited", 0)
            listed = [u for u, n in self.d["batches"] for _ in range(n)]
            unit = listed[number] if number < len(listed) else plan[(number - len(listed)) % len(plan)]
            cost = size[unit] // 200 * price[unit]
            if money - cost < self.d["treasury_floor"]:
                break
            place = places[self.kept.setdefault("place", 0) // self.d["full"] % len(places)]
            result = self.verb("city_order", "recruit-standing", city_id=place["id"], unit_type_id=unit, troops=size[unit])
            if not result["accepted"]:
                break
            money -= cost
            self.kept["recruited"] += 1
            self.kept["place"] += 1

    def fortify(self):
        for name in self.d["fortify"]:
            city = self.cities.get(name)
            if city and city["owner"] == self.me and city["fortificationCode"] < 75:
                self.verb("city_order", "order-city", city_id=name, order_id="fortify", points=min(10, 75 - city["fortificationCode"]))

    def supply(self, army):
        room = army["troops"] // 100 - army["supplyTons"]
        for dx, dy in NEAR:
            city = self.at.get((army["x"] + dx, army["y"] + dy))
            if room > 20 and city and city["owner"] == self.me:
                result = self.verb("supply_order", "buy", army_id=army["id"], city_id=city["id"], tons=room)
                if result["accepted"]:
                    now = self.read("get_city", city_id=city["id"])["city"]["supplyTons"]
                    room = 0 if now > 0 else room // 2

    def consolidate(self, army):
        """Two worn units of one type become one, which frees a place in the stack."""
        size = {"archers": 3500, "light_infantry": 15000, "heavy_infantry": 6000, "light_cavalry": 7000, "heavy_cavalry": 2500}
        for _ in range(12):
            if army["units"] < 8:
                return
            units = self.read("get_force", unit_id=army["id"])["units"]
            pair = None
            order = sorted((u["troops"], i) for i, u in enumerate(units) if not u["mercenary"])
            for a, (troops, i) in enumerate(order):
                for more, j in order[a + 1:]:
                    if units[i]["unitTypeId"] == units[j]["unitTypeId"] and troops + more <= size[units[i]["unitTypeId"]]:
                        pair = (min(i, j), max(i, j))
                if pair:
                    break
            if not pair or not self.verb("army_order", "join-units", army_id=army["id"], unit_indexes=list(pair))["accepted"]:
                return
            army["units"] -= 1

    def hire(self, army):
        """Mercenaries beside the army: they do not count toward mobilization. Their pay comes from the army's purse."""
        if not self.d["mercenaries"] or army["units"] >= self.limit(army):
            return
        spare = self.money - self.d["treasury_floor"] - self.d["mercenary_reserve"] + 2 * min(0, self.net())
        weight = {"light_infantry": 1, "archers": 3, "heavy_infantry": 1.5, "light_cavalry": 1, "heavy_cavalry": 1}
        price = {"archers": 1, "light_infantry": 1, "heavy_infantry": 2, "light_cavalry": 3, "heavy_cavalry": 4}
        for offer in sorted(self.offers, key=lambda o: -o["troops"] * weight[o["unitTypeId"]]):
            city = self.at.get((offer["x"], offer["y"]))
            if cheb((army["x"], army["y"]), (offer["x"], offer["y"])) != 1 or offer["troops"] < 2000 or city is None or self.hostile(city["owner"]):
                continue
            cost = offer["troops"] * price[offer["unitTypeId"]] // 1000 * offer["quality"]
            if army["units"] >= self.limit(army) or army["troops"] + offer["troops"] > 100000 or cost + 100 > min(spare, 1000):
                continue
            if army["money"] < cost + 50:
                amount = min(1000, cost + 150 - army["money"])
                if not self.verb("supply_order", "transfer-money", unit_id=army["id"], amount=amount)["accepted"]:
                    return
                army["money"] += amount
                self.money -= amount
                spare -= amount
            if self.verb("recruitment_order", "hire-mercenary", army_id=army["id"], pool_slot=offer["slotIndex"])["accepted"]:
                army["units"] += 1
                army["troops"] += offer["troops"]
                army["money"] -= cost
                self.hired += offer["troops"]
                self.offers.remove(offer)

    def pay(self):
        """Before the quarter ends every purse holds the mercenaries' pay; an empty one loses them."""
        if self.turn % 6 != 5:
            return
        price = {"archers": 1, "light_infantry": 1, "heavy_infantry": 2, "light_cavalry": 3, "heavy_cavalry": 4}
        for army in self.mine():
            units = self.read("get_force", unit_id=army["id"])["units"]
            due = sum(u["troops"] // 200 * price[u["unitTypeId"]] * u["quality"] // 5 for u in units if u["mercenary"])
            if due and army["money"] < due + 20:
                self.verb("supply_order", "transfer-money", unit_id=army["id"], amount=min(1000, due + 20 - army["money"]))

    def limit(self, army):
        """The first `heavy` stacks fill up to twenty units; the others stay at `full`."""
        largest = sorted(self.mine(), key=lambda a: (-a["siegeStrength"], a["id"]))[:self.d["heavy"]]
        return 20 if any(a["id"] == army["id"] for a in largest) else self.d["full"]

    def merge(self):
        """Joins neighbours into one stack while the unit and troop limits allow. The one that waits longest is absorbed."""
        again = True
        while again:
            again = False
            mine = sorted(self.mine(), key=lambda a: (-a["units"], a["id"]))
            for a in mine:
                for b in mine:
                    if a["id"] != b["id"] and cheb((a["x"], a["y"]), (b["x"], b["y"])) == 1 and a["units"] + b["units"] <= self.limit(a) \
                            and a["troops"] + b["troops"] <= 100000 and (a["units"] < self.d["march"] and b["units"] < self.d["march"]):
                        if self.verb("army_order", "join-armies", army_id=a["id"], absorbed_army_id=b["id"])["accepted"]:
                            self.refresh_armies()
                            again = True
                            break
                if again:
                    break

    def strike(self, army, reach):
        """Destroys a hostile army that this one clearly outmatches and can reach now."""
        best = None
        for other in self.armies.values():
            if not self.hostile(other["nation"]) or other["aboard"] or army["fieldStrength"] < other["fieldStrength"] * self.d["attack_ratio"]:
                continue
            for tile, cost in reach.items():
                if cheb(tile, (other["x"], other["y"])) == 1 and cost < army["moves"]:
                    score = (other["fieldStrength"], -cost)
                    if best is None or score > best[0]:
                        best = (score, tile, other["id"])
        if best is None:
            return False
        self.go(army, best[1])
        done = self.order("attack", attacker_id=army["id"], target_id=best[2])["accepted"]
        if done:
            self.fights += 1
        return done

    def go(self, army, tile):
        if tile != (army["x"], army["y"]):
            if self.order("move_unit", unit_id=army["id"], x=tile[0], y=tile[1])["accepted"]:
                army["x"], army["y"] = tile

    def staging(self, army):
        """Waits beside a recruiting town while units are still coming, or at the muster until the train is strong enough."""
        muster = self.d["muster"]
        if muster and (post := self.cities[muster["city"]]) and cheb((army["x"], army["y"]), (post["x"], post["y"])) <= 2 \
                and army["siegeStrength"] >= 4 * army["fieldStrength"] and army["units"] < 20 and self.rested(army) < muster["strength"]:
            return True
        if army["units"] >= self.d["march"] or army["siegeStrength"] >= self.d["minimum_strength"] and army["id"].startswith("army-"):
            return False
        places = {c["id"]: c for c in self.recruit_cities()}
        soon = sum(1 for s in self.own["training"] if s["cityId"] in places and not s["ready"] and s["stateCode"] >= s["readyAtStateCode"] - 8
                   and cheb((places[s["cityId"]]["x"], places[s["cityId"]]["y"]), (army["x"], army["y"])) <= 2)
        return soon > 0

    def shop(self, army, reach):
        """A worn stack goes out of its way for mercenaries when it can be beside them soon."""
        flush = self.money > self.d["flush"]  # money to spare: go further and take smaller offers
        if not self.d["mercenaries"] or army["units"] > (17 if flush else self.d["shop_below"]) or army["troops"] > 85000 \
                or self.money - self.d["treasury_floor"] - self.d["mercenary_reserve"] + 2 * min(0, self.net()) < 500:
            return False
        weight = {"light_infantry": 1, "archers": 3, "heavy_infantry": 1.5, "light_cavalry": 1, "heavy_cavalry": 1}
        worth = {}
        for offer in self.offers:
            city = self.at.get((offer["x"], offer["y"]))
            if city and not self.hostile(city["owner"]) and offer["troops"] >= 2000:
                worth[(offer["x"], offer["y"])] = worth.get((offer["x"], offer["y"]), 0) + offer["troops"] * weight[offer["unitTypeId"]]
        best = None
        for spot, amount in worth.items():
            if cheb(spot, (army["x"], army["y"])) > 34 or ("shop", spot) in self.claimed:
                continue
            distance = self.field(spot).get((army["x"], army["y"]))
            if distance is not None and distance <= self.d["shop_far" if flush or army["units"] <= self.d["shop_small"] else "shop_distance"] \
                    and amount / (4 + distance) > (best or (self.d["shop_least"] / (2 if flush else 1),))[0]:
                best = (amount / (4 + distance), spot)
        if best is None:
            return False
        field = self.field(best[1])
        steps = [(field.get(tile, 1 << 30), cost, tile) for tile, cost in reach.items() if not self.threat(tile, army)]
        if not steps:
            return False
        self.claimed[("shop", best[1])] = 1
        step = min(steps)
        self.go(army, step[2])
        self.supply(army)
        self.hire(army)
        return step[0] > 0 or army["moves"] <= step[1]

    def pantry(self, tile):
        """An own town beside the tile that is large enough to feed an army."""
        return any((c := self.at.get((tile[0] + dx, tile[1] + dy))) and c["owner"] == self.me and c["populationThousands"] >= 8 for dx, dy in NEAR)

    def rest(self, army, reach):
        safe = [(not self.pantry(tile), cost, tile) for tile, cost in reach.items() if not self.threat(tile, army)]
        if safe:
            self.go(army, min(safe)[2])
        self.supply(army)

    def march(self, army):
        if army["moves"] <= 0:
            self.supply(army)
            return
        self.supply(army)
        if self.turn % 3 == 0:
            self.consolidate(army)
        self.hire(army)
        reach = self.tiles(army)
        if self.strike(army, reach):
            return
        if self.staging(army):
            return
        train = self.is_train(army)
        if not train and self.batter(army, reach):
            return
        choices = self.targets(army) if army["siegeStrength"] >= 8000 else []
        if (army["units"] <= (12 if self.money > self.d["flush"] else 6) or not (choices and min(c[2] for c in choices[:3]) <= 1)) and not train and self.shop(army, reach):
            return
        free = [c for c in choices if self.claimed.get(c[1], 0) < 1 or c[1] == self.gather]
        # Keep last turn's goal unless something can be taken at once or another goal is far better.
        goals = self.kept.setdefault("goals", {})
        old = next((c for c in choices if c[1] == goals.get(army["id"])), None)
        order = free or choices
        if old and self.claimed.get(old[1], 0) < 1:
            order = [c for c in order if c[2] <= 1 or c[0] > 2.5 * old[0]][:2] + [old] + order
        for _, name, _ in order[:8]:
            if name.startswith("army:"):
                other = self.armies.get(name[5:])
                if other is None or self.claimed.get(name, 0) >= 1:
                    continue
                field = self.field((other["x"], other["y"]))
                steps = [(field.get(tile, 1 << 30), cost, tile) for tile, cost in reach.items() if not self.threat(tile, army)]
                if steps and min(steps)[0] < 1 << 30:
                    self.claimed[name] = 1
                    goals[army["id"]] = name
                    self.go(army, min(steps)[2])
                    self.supply(army)
                    return
                continue
            city = self.cities[name]
            goal = (city["x"], city["y"])
            field = self.field(goal)
            ready = [(cost, tile) for tile, cost in reach.items() if cheb(tile, goal) == 1 and cost < army["moves"]]
            if ready and city["defenceStrength"] * 1.02 >= army["siegeStrength"] and city["owner"] not in self.d["batter"]:
                self.claimed[name] = 1  # rest in reach until the morale is there
                self.rest(army, reach)
                return
            safe = [r for r in ready if not self.threat(r[1], army)]
            if ready and (safe or self.value(city, army["siegeStrength"]) >= self.d["jackpot"]):
                self.claimed[name] = 1
                self.go(army, min(safe or ready)[1])
                before = city["owner"]
                if self.order("attack", attacker_id=army["id"], target_id=name)["accepted"]:
                    self.sieges += 1
                    self.refresh_cities()
                    self.nations = {n["id"]: n for n in self.read("list_nations")["nations"]}
                    self.relation = {n["id"]: n["relationToYou"] for n in self.nations.values()}
                    self.log("  %s (%d) took %s from %s" % (army["id"], army["siegeStrength"], name, before) if self.cities[name]["owner"] == self.me
                             else "  %s (%d) FAILED at %s, now %d" % (army["id"], army["siegeStrength"], name, self.cities[name]["defenceStrength"]))
                    self.refresh_armies()
                    if army["id"] in self.armies:
                        self.supply(self.armies[army["id"]])
                        self.hire(self.armies[army["id"]])
                return
            hungry = army["supplyTons"] * 100 < army["troops"] * 45 // 100
            steps = [(field.get(tile, 1 << 30) - (3 if hungry and self.pantry(tile) else 0), cost, tile)
                     for tile, cost in reach.items() if not self.threat(tile, army)]
            if steps:
                best = min(steps)
                if best[0] < field.get((army["x"], army["y"]), 1 << 30):
                    self.claimed[name] = 1
                    goals[army["id"]] = name
                    self.go(army, best[2])
                    self.supply(army)
                    return
        # Nothing to take: stay clear of danger, or join the nearest stack.
        if self.threat((army["x"], army["y"]), army):
            safe = [(cost, tile) for tile, cost in reach.items() if not self.threat(tile, army)]
            if safe:
                self.go(army, min(safe)[1])
                return
        mates = [a for a in self.mine() if a["id"] != army["id"] and a["units"] + army["units"] <= self.limit(a) and a["troops"] + army["troops"] <= 100000]
        for mate in sorted(mates, key=lambda a: cheb((a["x"], a["y"]), (army["x"], army["y"]))):
            field = self.field((mate["x"], mate["y"]))
            steps = [(field.get(tile, 1 << 30), cost, tile) for tile, cost in reach.items() if not self.threat(tile, army)]
            if steps and min(steps)[0] < 1 << 30:
                self.go(army, min(steps)[2])
                return

    # ---- the crossing ------------------------------------------------------------------------------------------------------------
    def bridges(self):
        """directives.bridges = [{"port": city, "tile": [x, y], "far": city, "stacks": n, "ships": 100}]: a fleet built at the port and
        parked on a sea tile that touches both shores. An army beside it embarks and lands on the other shore in the same turn. `stacks`
        is how many stacks the player wants on the far side now."""
        for number, plan in enumerate(self.d["bridges"]):
            name = "bridge%d" % number
            tile, far = tuple(plan["tile"]), self.cities[plan["far"]]
            away = self.field((far["x"], far["y"]))
            fleets = {f["id"]: f for f in self.read("list_fleets", nation=self.me)["fleets"]}
            fleet = next((f for i, f in fleets.items() if i.startswith(name)), None)
            if plan.get("after") and any(self.nations.get(n, {}).get("cities", 0) > plan.get("left", 0) for n in plan["after"]):
                continue
            if plan.get("capital") and not far["capital"]:  # an island worth a landing only while its owner's capital is there
                continue
            if fleet is None:
                port = self.cities[plan["port"]]
                if port["owner"] == self.me and plan["stacks"] > 0:
                    self.kept["ships"] = self.kept.get("ships", 0) + 1
                    self.verb("city_order", "order-fleet", city_id=port["id"], ships=plan.get("ships", 100), new_fleet_id="%s-%d" % (name, self.kept["ships"]))
                continue
            if fleet["underConstruction"]:
                continue
            for c in self.cities.values():
                if c["owner"] == self.me and cheb((c["x"], c["y"]), (fleet["x"], fleet["y"])) <= 1:
                    room = fleet["ships"] * 8 - fleet["supplyTons"]
                    if room > 100:
                        self.verb("supply_order", "buy-fleet-supply", fleet_id=fleet["id"], city_id=c["id"], tons=room)
                    if fleet["conditionPercent"] < 85:
                        self.verb("fleet_order", "repair-fleet", fleet_id=fleet["id"], points=100 - fleet["conditionPercent"])
                    break
            if (fleet["x"], fleet["y"]) != tile:
                self.sail(fleet, tile)
                continue
            limit = fleet["ships"] * 500
            # Whoever stands on the few tiles beside the ferry goes first: nobody else can use them.
            wanted = plan["stacks"] - sum(1 for a in self.mine() if (a["x"], a["y"]) in away and a["siegeStrength"] >= self.d["minimum_strength"])
            for army in [a for a in self.mine() if cheb((a["x"], a["y"]), tile) == 1 and (a["x"], a["y"]) not in away]:
                if wanted > 0 or army["id"] in self.kept["following"]:
                    self.reserved.add(army["id"])
                    self.cross(army, fleet, tile, away, limit)
            for army in [a for a in self.mine() if a["id"] in self.overseas and (a["x"], a["y"]) not in away]:
                self.reserved.add(army["id"])
                self.cross(army, fleet, tile, away, limit)
            there = [a for a in self.mine() if (a["x"], a["y"]) in away and a["siegeStrength"] >= self.d["minimum_strength"]]
            here = [a for a in self.mine() if not self.staging(a) and (a["x"], a["y"]) not in away and (a["x"], a["y"]) in self.field(tile)
                    and not self.is_train(a) and a["id"] not in self.reserved and a["siegeStrength"] >= self.d["minimum_strength"]]
            here.sort(key=lambda a: (self.field(tile)[(a["x"], a["y"])], a["id"]))
            for army in here[:max(0, plan["stacks"] - len(there))]:
                self.reserved.add(army["id"])
                self.cross(army, fleet, tile, away, limit)
            # What a split left behind on the near shore follows.
            for army in [a for a in self.mine() if a["id"] in self.kept.setdefault("following", []) and (a["x"], a["y"]) not in away]:
                self.reserved.add(army["id"])
                self.cross(army, fleet, tile, away, limit)

    def cross(self, army, fleet, tile, away, limit):
        if army["moves"] > 0 and cheb((army["x"], army["y"]), tile) > 1:
            self.supply(army)
            field = self.field(tile)
            steps = [(field.get(t, 1 << 30), cost, t) for t, cost in self.tiles(army).items() if not self.threat(t, army)]
            if steps:
                self.go(army, min(steps)[2])
        if cheb((army["x"], army["y"]), tile) > 1:
            return
        if army["troops"] > limit:
            units = self.read("get_force", unit_id=army["id"])["units"]
            order = sorted(range(len(units)), key=lambda i: (units[i]["unitTypeId"], -units[i]["troops"]))
            stay, load = [], 0  # what this trip carries; the rest follows, in more than one part when it must
            for i in order[0::2] + order[1::2]:
                if load + units[i]["troops"] <= limit:
                    stay.append(i)
                    load += units[i]["troops"]
            second = [i for i in range(len(units)) if i not in stay]
            if not stay or not second:
                return
            self.kept["named"] += 1
            name = "s%d" % self.kept["named"]
            if not self.verb("army_order", "split-army", army_id=army["id"], new_army_id=name, unit_indexes=sorted(second))["accepted"]:
                return
            self.kept["following"].append(name)
            self.refresh_armies()
            army = self.armies[army["id"]]
            if army["troops"] > limit:
                return
        taken = {(a["x"], a["y"]) for a in self.armies.values()}
        spots = [(tile[0] + dx, tile[1] + dy) for dx, dy in NEAR if (tile[0] + dx, tile[1] + dy) in away and (tile[0] + dx, tile[1] + dy) not in taken]
        if spots and self.verb("fleet_order", "embark-army", army_id=army["id"], fleet_id=fleet["id"])["accepted"]:
            if self.verb("fleet_order", "disembark-army", army_id=army["id"], x=spots[0][0], y=spots[0][1])["accepted"]:
                self.log("  %s crossed to %d,%d" % (army["id"], *spots[0]))
            self.refresh_armies()

    def sail(self, fleet, goal):
        reach = self.tiles(fleet)
        dist, queue = {goal: 0}, [(0, goal)]
        while queue:
            d, p = heapq.heappop(queue)
            if d > dist[p]:
                continue
            for dx, dy in NEAR:
                n = (p[0] + dx, p[1] + dy)
                if 0 <= n[0] < self.w and 0 <= n[1] < self.h and self.rows[n[1]][n[0]] in self.sea:
                    step = d + self.cost[self.rows[p[1]][p[0]]]
                    if step < dist.get(n, 1 << 30):
                        dist[n] = step
                        heapq.heappush(queue, (step, n))
        best = min((dist.get(tile, 1 << 30), cost, tile) for tile, cost in reach.items())
        if best[2] != (fleet["x"], fleet["y"]):
            self.order("move_unit", unit_id=fleet["id"], x=best[2][0], y=best[2][1])

    def log(self, text):
        print(text, flush=True)

    def play_turn(self):
        self.open_turn()
        if self.status["isGameOver"] or any(s["fallen"] for s in self.status["seats"] if s["nationId"] == self.me):
            return False
        self.guarded = {}
        self.claimed, self.reserved, self.sieges, self.fights = {}, set(), 0, 0
        self.diplomacy()
        self.mobilize()
        self.refresh_armies()
        for army in list(self.mine()):
            if self.limit(army) < army["units"] and army["id"].startswith("s") and army["units"] >= 2 * self.d["march"]:
                self.kept["named"] += 1
                if self.verb("army_order", "split-army", army_id=army["id"], new_army_id="s%d" % self.kept["named"],
                             unit_indexes=list(range(1, army["units"], 2)))["accepted"]:
                    self.kept.setdefault("halves", []).append("s%d" % self.kept["named"])
                    self.refresh_armies()
        self.merge()
        self.fortify()
        self.recruit()
        self.overseas = set()
        self.gather = self.last_wall()
        # The main effort: the first nation of the list that still stands gets every heavy stack that can reach it.
        self.main = next((n for n in self.d["main"] if self.nations.get(n, {}).get("cities", 0) > 0), None)
        self.assign_trains()
        self.bridges()
        self.pay()
        self.money = self.read("get_status")["you"]["treasury"]
        self.solvency()
        self.besieged = {}
        for army in self.mine():
            goal = self.cities.get(self.kept["goals"].get(army["id"], ""))
            if self.is_train(army) and goal and goal["owner"] in self.d["batter"] and goal["capital"] \
                    and cheb((goal["x"], goal["y"]), (army["x"], army["y"])) <= 8 and goal["defenceStrength"] * 1.02 >= army["siegeStrength"]:
                self.besieged[goal["id"]] = army["id"]
        near = lambda a: any(cheb((a["x"], a["y"]), (self.cities[c]["x"], self.cities[c]["y"])) <= 12 for c in self.besieged)
        for army in sorted(self.mine(), key=lambda a: (2 if a["id"] in self.besieged.values() else 0 if near(a) else 1 if self.is_train(a) else 3,
                                                       a["siegeStrength"] if near(a) else -a["siegeStrength"])):
            if army["id"] in self.armies and army["id"] not in self.reserved:
                self.march(self.armies[army["id"]])
        you = self.read("get_status")["you"]
        self.log("turn %d: %d cities, $%d (floor %d), unity %d, tax %d, stacks %s, training %d, sieges %d, fights %d, hired %d%s" % (
            self.turn, you["cities"], you["treasury"], -self.own["debtLimit"], you["unity"], you["taxRatePercent"],
            "%dk men, wars %s, " % (sum(a["troops"] for a in self.mine()) // 1000, ",".join(sorted(n[:3] + str(self.nations[n]["cities"]) + "u" + str(self.nations[n]["unity"]) for n, r in self.relation.items() if r == "war")))
            + "enemy top %s, " % " ".join("%s%dk@%d,%d" % (a["nation"][:3], a["fieldStrength"] // 1000, a["x"], a["y"]) for a in sorted((a for a in self.armies.values() if self.hostile(a["nation"])), key=lambda a: -a["fieldStrength"])[:3])
            + " ".join("%s:%du/%dk/s%dk/f%dk@%d,%d%s" % (a["id"] + ("*" if self.is_train(a) else ""), a["units"], a["troops"] // 1000, a["siegeStrength"] // 1000, a["fieldStrength"] // 1000, a["x"], a["y"], ">" + self.kept["goals"].get(a["id"], ""))
                     for a in sorted(self.mine(), key=lambda a: -a["siegeStrength"])[:6]),
            len(self.own["training"]), self.sieges, self.fights, self.hired, " refused " + str(self.refused) if self.refused else ""))
        self.order("end_turn")
        with open(self.state + ".tmp", "w") as file:
            json.dump(self.kept, file)
        os.replace(self.state + ".tmp", self.state)
        return True


def main():
    turns = int(sys.argv[sys.argv.index("--turns") + 1]) if "--turns" in sys.argv else 1
    commander = Commander(sys.argv[1])
    start = time.time()
    for _ in range(turns):
        if not commander.play_turn():
            print("the game or the seat is over")
            break
    print("%.1f s" % (time.time() - start))


if __name__ == "__main__":
    main()
