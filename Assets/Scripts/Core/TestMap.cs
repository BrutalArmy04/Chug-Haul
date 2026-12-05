namespace ChugHaul.Core
{
    /// <summary>
    /// The map the whole sprint is played and tested on:
    /// raw material -> factory -> product -> town, including a transfer between two lines.
    ///
    /// SKETCH (schematic, not to scale; exact positions are in the table below).
    /// Altitude is a level: 0 plain, 1 hills, 2-3 mountains.
    /// "^" marks a steep segment, "~" a water crossing.
    ///
    ///                                                           (7) MINE  alt 1
    ///                                                                 O
    ///                                                                /
    ///                                                               /   L7
    ///     (2) BRASOV  alt 3                        (3) SIBIU  alt 1
    ///         O================ L5 ================O
    ///        /^                                      \
    ///       / ^ L5 (steep)                            \   L3
    ///      /  ^                                        \
    ///     /                                             \                    (6) FOREST  alt 3
    ///    /                                               \                          O
    ///   O ~~~~~~~~~~ L4 (river crossing) ~~~~~~~~~~~~~~~~~~O^^^^ L6 (steep) ^^^^^^^^^^/
    /// (1) BUCHAREST  alt 0                          (4) CLUJ  alt 1
    ///    /
    ///   /   L5 = Farm - Bucharest - Brasov - Sibiu
    ///  O
    /// (5) FARM  alt 0
    ///
    /// Positions are spaced so that every segment is longer than two node buildings side by side
    /// (shortest: about 7 units); otherwise the buildings' colliders hide the line from clicks.
    ///
    /// id  node       kind      x   z  alt  wants               makes / factory
    /// 1   Bucharest  City      0   0   0   Lumber, Ore
    /// 2   Brasov     City      2  14   3   Grain, Lumber       factory: Grain -> Food
    /// 3   Sibiu      City     16  14   1   Food, Grain
    /// 4   Cluj       City     18   0   1   Logs, Food          factory: Logs -> Lumber
    /// 5   Farm       Industry -6  -4   0   -                   Grain
    /// 6   Forest     Industry 24   6   3   -                   Logs
    /// 7   Mine       Industry 22  18   1   -                   Ore
    ///
    /// Lines never share a segment: two lines on the same track would overlap and be
    /// impossible to tell apart when clicked. (There is no L1 or L2: L5 runs that track.)
    ///
    /// line  stops (node ids)   cost  notes
    /// L3    3 - 4              25    flat
    /// L4    1 - 4              40    water crossing (river), gentle climb (gradient ~0.06)
    /// L5    5 - 1 - 2 - 3      70    4 stops: Farm, Bucharest, Brasov, Sibiu. Bucharest - Brasov is steep
    ///                                (0 to 3, gradient ~0.21), Brasov - Sibiu less so (~0.14)
    /// L6    6 - 4              20    steep (3 to 1, gradient ~0.24)
    /// L7    7 - 3              20    flat
    ///
    /// CHAINS
    /// Food:   Farm -L5-> Brasov (factory) -L5-> Bucharest (does not want Food: lands in its depot)
    ///         -L4-> Cluj (wants Food). Bucharest is the transfer between L5 and L4.
    ///         (Sibiu also buys Food, directly from Brasov on L5.)
    /// Lumber: Forest -L6-> Cluj (factory) -L4-> Bucharest (wants Lumber).
    /// Ore:    Mine -L7-> Sibiu (does not want Ore: depot) -L5-> Bucharest (wants Ore). Transfer at Sibiu.
    /// </summary>
    public static class TestMap
    {
        public static Network Create()
        {
            var cargo = new CargoCatalog(new EconomyConfig().Cargos);

            CargoType grain = cargo.GetByName("Grain");
            CargoType logs = cargo.GetByName("Logs");
            CargoType ore = cargo.GetByName("Ore");
            CargoType food = cargo.GetByName("Food");
            CargoType lumber = cargo.GetByName("Lumber");

            // Cities: they make nothing themselves (a factory's output goes straight into
            // the depot), and each wants a different set of goods.
            Node bucharest = new Node(1, "Bucharest", 0, 0,
                demands: new[] { lumber, ore }, altitude: 0);

            // Brasov's factory turns Grain into Food.
            Node brasov = new Node(2, "Brasov", 2, 14,
                demands: new[] { grain, lumber },
                factory: new Factory(grain, food), altitude: 3);

            Node sibiu = new Node(3, "Sibiu", 16, 14,
                demands: new[] { food, grain }, altitude: 1);

            // Cluj's factory turns Logs into Lumber.
            Node cluj = new Node(4, "Cluj", 18, 0,
                demands: new[] { logs, food },
                factory: new Factory(logs, lumber), altitude: 1);

            // Raw-material industries: one cargo each, no demands.
            Node farm = new Node(5, "Farm", -6, -4,
                produces: new[] { grain }, kind: NodeKind.Industry, altitude: 0);

            Node forest = new Node(6, "Forest", 24, 6,
                produces: new[] { logs }, kind: NodeKind.Industry, altitude: 3);

            Node mine = new Node(7, "Mine", 22, 18,
                produces: new[] { ore }, kind: NodeKind.Industry, altitude: 1);

            // Costs are rough first values; they get balanced later.
            // No line 1 or 2: line 5 runs Bucharest - Brasov - Sibiu, and lines never share track.
            Line line3 = new Line(3, new[] { sibiu, cluj }, 25);
            Line line4 = new Line(4, new[] { bucharest, cluj }, 40, crossesWater: new[] { true });

            // 4-stop line, and the Farm's only way out. Bucharest (middle stop) and Sibiu (end)
            // are shared with other lines.
            Line line5 = new Line(5, new[] { farm, bucharest, brasov, sibiu }, 70);

            // Pickup lines for the other industries.
            Line line6 = new Line(6, new[] { forest, cluj }, 20);
            Line line7 = new Line(7, new[] { mine, sibiu }, 20);

            return new Network(
                new[] { bucharest, brasov, sibiu, cluj, farm, forest, mine },
                new[] { line3, line4, line5, line6, line7 }
            );
        }
    }
}
