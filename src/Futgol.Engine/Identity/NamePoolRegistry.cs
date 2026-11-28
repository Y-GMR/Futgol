namespace Futgol.Engine.Identity
{
    using System;
    using System.Collections.Generic;
    using Futgol.Engine.Entities;
    public enum EuropeanRegion
    {
        UnitedKingdom,
        Spain,
        Germany,
        France,
        Italy
    }

    public enum Region
    {
        UnitedKingdom,
        Spain,
        Germany,
        France,
        Italy
    }

    public enum PlayerPosition
    {
        Goalkeeper,
        Defender,
        Midfielder,
        Forward
    }

    public class PlayerIdentity
    {
        public string FirstName { get; set; } = string.Empty;
        public string? MiddleName { get; set; }
        public string LastName { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string FullNameWithMiddle => string.IsNullOrWhiteSpace(MiddleName) ? FullName : $"{FirstName} {MiddleName} {LastName}";
        public string DisplayName { get; set; } = string.Empty;
        public EuropeanRegion Region { get; set; }

        public override string ToString() => FullName;
    }

    public static class NamePoolRegistry
    {
        #region United Kingdom Pools (125 First, 55 Middle, 125 Last)

        private static readonly string[] UkFirstNames =
        {
            "Harry", "Oliver", "George", "Jack", "James", "William", "Charlie", "Thomas", "Jude", "Declan",
            "Marcus", "Trent", "Phil", "Bukayo", "Jordan", "John", "Mason", "Conor", "Callum", "Lewis",
            "Alfie", "Archie", "Joshua", "Freddie", "Ethan", "Isaac", "Alexander", "Lucas", "Daniel", "Edward",
            "Samuel", "Henry", "Joseph", "Benjamin", "Max", "Sebastian", "Harrison", "Adam", "Dylan", "Arthur",
            "Toby", "Harvey", "Nathan", "Luke", "Leo", "Liam", "Ryan", "Aaron", "Cameron", "Finlay",
            "Ewan", "Fraser", "Scott", "Ross", "Kieran", "Gregor", "Alistair", "Stuart", "Duncan", "Colin",
            "Gareth", "Rhys", "Owen", "Ieuan", "Morgan", "Evan", "Lewys", "Steffan", "Carwyn", "Rhodri",
            "Elis", "Harri", "Cai", "Gethin", "Tomos", "Osian", "Ioan", "Cian", "Aneurin", "Leighton",
            "Tyler", "Ellis", "Corey", "Kyle", "Jamie", "Bradley", "Joe", "Dominic", "Alex", "Ben",
            "Cole", "Anthony", "Reece", "Kobbie", "Curtis", "Dean", "Brandon", "Hayden", "Craig", "Robbie",
            "Keith", "Malcolm", "Gordon", "Trevor", "Nigel", "Ian", "Alan", "Gary", "Wayne", "Terry",
            "Glenn", "Bobby", "Bryan", "Roy", "David", "Paul", "Matthew", "Jacob", "Noah", "Zachary",
            "Reuben", "Oscar", "Theo", "Finley", "Rowan"
        };

        private static readonly string[] UkMiddleNames =
        {
            "James", "William", "Alexander", "Edward", "Thomas", "George", "John", "Robert", "David", "Michael",
            "Charles", "Richard", "Joseph", "Paul", "Andrew", "Scott", "Patrick", "Christopher", "Daniel", "Francis",
            "Lee", "Anthony", "Mark", "Stephen", "Peter", "Henry", "Philip", "Alan", "Arthur", "Douglas",
            "Kenneth", "Stuart", "Lewis", "Campbell", "Donald", "Ronald", "Ian", "Graham", "Keith", "Owen",
            "Rhys", "Llewellyn", "Morgan", "Brian", "Wayne", "Bruce", "Malcolm", "Victor", "Raymond", "Geoffrey",
            "Stanley", "Gordon", "Frederick", "Albert", "Bernard"
        };

        private static readonly string[] UkLastNames =
        {
            "Kane", "Bellingham", "Foden", "Saka", "Rice", "Stones", "Pickford", "Walker", "Alexander-Arnold", "Maguire",
            "Shaw", "Henderson", "Trippier", "Sterling", "Rashford", "Grealish", "Maddison", "Ramsdale", "Gallagher", "Palmer",
            "Mainoo", "Gordon", "Bowen", "Watkins", "Toney", "Colwill", "Guehi", "Dunk", "Konsa", "Pope",
            "Robertson", "McTominay", "McGinn", "Tierney", "Gilmour", "Christie", "Adams", "Dykes", "Hanley", "Porteous",
            "Patterson", "Ralston", "McKenna", "Hendry", "Gunn", "Armstrong", "McLean", "McGregor", "Ferguson", "Shankland",
            "Ramsey", "Davies", "Rodon", "Roberts", "Ampadu", "Wilson", "Johnson", "Mepham", "Ward", "Cabalgo",
            "Moore", "Brooks", "Broadhead", "Cullen", "Sheehan", "Fox", "Hennessey", "Williams", "Taylor", "Smith",
            "Jones", "Brown", "Evans", "Wright", "Green", "Hall", "Clarke", "Cooper", "Hughes", "Edwards",
            "Turner", "Phillips", "Campbell", "Parker", "Collins", "Stewart", "Morris", "Rogers", "Reed", "Cook",
            "Bell", "Murphy", "Bailey", "Rivera", "Kelly", "Cox", "Howard", "Richardson", "Watson", "Wood",
            "Bennett", "Gray", "Barnes", "Harrison", "Gibson", "Marshall", "Mitchell", "Murray", "Webb", "Simpson",
            "Stevens", "Tucker", "Foster", "Owen", "Fletcher", "Barker", "Walsh", "Booth", "Reynolds", "Sharp",
            "Chambers", "Pearson", "Griffin", "Knight", "Elliott"
        };

        #endregion

        #region Spain Pools (125 First, 55 Middle, 125 Last)

        private static readonly string[] SpainFirstNames =
        {
            "Álvaro", "Rodrigo", "Ferran", "Pedri", "Gavi", "Lamine", "Dani", "Unai", "Aymeric", "Robin",
            "Marc", "Alejandro", "Mikel", "Martin", "Nico", "Alex", "David", "Sergio", "Iker", "Gerard",
            "Carles", "Jordi", "Andrés", "Xavi", "Cesc", "Fernando", "Raúl", "Marcos", "Koke", "Saúl",
            "Pablo", "Borja", "Iago", "Lucas", "Nacho", "Kepa", "Robert", "Pau", "Bryan", "Yeremy",
            "Fermín", "Aleix", "Joan", "Ansu", "Brais", "Oihan", "Aitor", "Asier", "Iñigo", "Julen",
            "Ander", "Gorka", "Jon", "Beñat", "Xabier", "Igor", "Aimar", "Guillermo", "Hugo", "Diego",
            "Mateo", "Adrián", "Leo", "Manuel", "Javier", "Gonzalo", "Iván", "Rubén", "Carlos", "Alberto",
            "Enrique", "Miguel", "Jorge", "Jaime", "Rafael", "Francisco", "Antonio", "José", "Pedro", "Juan",
            "Luis", "Mario", "Héctor", "Gabriel", "Samuel", "Cristian", "Victor", "Tomás", "Félix", "Vicente",
            "Ramón", "Alfonso", "Emilio", "Santiago", "Joaquín", "Fabián", "Samu", "Joselu", "Fran", "Ayoze",
            "Arnau", "Cristhian", "Eric", "Jesús", "Juanlu", "Javi", "Pep", "Curro", "Salva", "Chema",
            "Manu", "Guille", "Pelayo", "Arturo", "Berto", "Lorenzo", "César", "Domingo", "Ismael", "Mariano",
            "Bautista", "Moises", "Esteban", "Agustín", "Ignacio"
        };

        private static readonly string[] SpainMiddleNames =
        {
            "José", "María", "Carlos", "Antonio", "Manuel", "Luis", "Javier", "Miguel", "Ángel", "Francisco",
            "Jesús", "David", "Daniel", "Fernando", "Ramón", "Ignacio", "Alberto", "Rafael", "Enrique", "Andrés",
            "Vicente", "Salvador", "Pablo", "Juan", "Pedro", "Alfonso", "Jorge", "Marcos", "Félix", "Gabriel",
            "Gonzalo", "Diego", "Emilio", "Tomás", "Santiago", "Eduardo", "Felipe", "Jaime", "Lorenzo", "Benito",
            "Cruz", "Santos", "Amador", "Beltrán", "Domingo", "Pascual", "Guillermo", "Esteban", "Sebastián", "Alonso",
            "Agustín", "Claudio", "Federico", "Bernardo", "Mariano"
        };

        private static readonly string[] SpainLastNames =
        {
            "Rodríguez", "Hernández", "García", "Martínez", "López", "González", "Pérez", "Sánchez", "Romero", "Fernández",
            "Torres", "Álvarez", "Ruíz", "Ramírez", "Flores", "Benítez", "Acosta", "Medina", "Herrera", "Aguirre",
            "Morata", "Carvajal", "Rodri", "Yamal", "Williams", "Olmo", "Cucurella", "Le Normand", "Simón", "Vivian",
            "Merino", "Oyarzabal", "Zubimendi", "Baena", "Grimaldo", "Raya", "Remiro", "Navas", "Laporte", "Ramos",
            "Piqué", "Puyol", "Casillas", "Iniesta", "Busquets", "Alba", "Villa", "Silva", "Fàbregas", "Alonso",
            "Cazorla", "Mata", "Senna", "Marchena", "Capdevila", "Arbeloa", "Reina", "Valdés", "Balde", "Cubarsí",
            "Asensio", "Isco", "Thiago", "Morientes", "Hierro", "Raúl", "Butragueño", "Camacho", "Míchel", "Gordillo",
            "Santillana", "Arconada", "Zamora", "Zarra", "Suárez", "Gento", "Navarro", "Serrano", "Molina", "Morales",
            "Ortega", "Delgado", "Castro", "Ortiz", "Rubio", "Marín", "Sanz", "Iglesias", "Núñez", "Garrido",
            "Cortés", "Castillo", "Santos", "Lozano", "Guerrero", "Cano", "Prieto", "Méndez", "Cruz", "Calvo",
            "Gallego", "Vidal", "Cabrera", "Campos", "Vega", "Fuentes", "Carrasco", "Díez", "Reyes", "Caballero",
            "Nieto", "Aguilar", "Pascual", "Santana", "Herrero", "Montero", "Hidalgo", "Giménez", "Ibáñez", "Ferrer",
            "Duran", "Santiago", "Benitez", "Vargas", "Mora"
        };

        #endregion

        #region Germany Pools (125 First, 55 Middle, 125 Last)

        private static readonly string[] GermanyFirstNames =
        {
            "Florian", "Jamal", "Joshua", "Kai", "İlkay", "Toni", "Manuel", "Antonio", "Jonathan", "Maximilian",
            "Nico", "Robert", "Thomas", "Leroy", "Deniz", "Chris", "Waldemar", "David", "Benjamin", "Pascal",
            "Robin", "Niclas", "Oliver", "Bastian", "Philipp", "Michael", "Miroslav", "Mesut", "Mats", "Jérôme",
            "Sami", "Lukas", "Per", "Jens", "Arne", "Torsten", "Kevin", "Marco", "Mario", "Julian",
            "Leon", "Serge", "Timo", "Niklas", "Thilo", "Jonas", "Matthias", "Emre", "Bernd", "Marc-André",
            "Alexander", "Felix", "Finn", "Elias", "Paul", "Noah", "Ben", "Moritz", "Jan", "Tim",
            "Tom", "Erik", "Hendrik", "Fabian", "Tobias", "Christoph", "Stefan", "Markus", "Christian", "Andreas",
            "Sebastian", "Daniel", "Patrick", "Martin", "Dominik", "Marcel", "Sven", "Lars", "Simon", "Johannes",
            "Hannes", "Anton", "Till", "Jakob", "Maxim", "Leonard", "Vincent", "Bennet", "Jannis", "Malte",
            "Jannik", "Lasse", "Kian", "Gerd", "Franz", "Sepp", "Lothar", "Jürgen", "Karl-Heinz", "Uli",
            "Rudi", "Berti", "Horst", "Günter", "Wolfgang", "Helmut", "Hans-Peter", "Klaus", "Dieter", "Manfred",
            "Uwe", "Dietmar", "Holger", "Carsten", "Heiko", "Olaf", "Guido", "Steffen", "Maik", "Armin",
            "Bodo", "Ronny", "Torben", "Lutz", "Gernot"
        };

        private static readonly string[] GermanyMiddleNames =
        {
            "Alexander", "Maximilian", "Christian", "Michael", "Stefan", "Thomas", "Andreas", "Johannes", "Peter", "Friedrich",
            "Wilhelm", "Heinrich", "Ludwig", "Karl", "Franz", "Josef", "Paul", "Georg", "Ernst", "Otto",
            "Walter", "Hans", "Werner", "Helmut", "Heinz", "Gerhard", "Günter", "Dieter", "Jürgen", "Klaus",
            "Wolfgang", "Manfred", "Horst", "Bernd", "Frank", "Ulrich", "Rainer", "Martin", "Joachim", "Robert",
            "Erich", "Richard", "Kurt", "Herbert", "Alfred", "Rudolf", "Bernhard", "Gustav", "Bruno", "Theodor",
            "Albert", "Hermann", "Reinhard", "Siegfried", "Werner"
        };

        private static readonly string[] GermanyLastNames =
        {
            "Müller", "Schmidt", "Schneider", "Fischer", "Weber", "Meyer", "Wagner", "Becker", "Schulz", "Hoffmann",
            "Schäfer", "Koch", "Bauer", "Richter", "Klein", "Wolf", "Schröder", "Neumann", "Schwarz", "Zimmermann",
            "Braun", "Krüger", "Hofmann", "Hartmann", "Lange", "Schmitt", "Werner", "Schmitz", "Krause", "Meier",
            "Kimmich", "Wirtz", "Musiala", "Havertz", "Gündoğan", "Kroos", "Neuer", "Rüdiger", "Tah", "Mittelstädt",
            "Schlotterbeck", "Andrich", "Groß", "Füllkrug", "Sané", "Undav", "Führich", "Raum", "Henrichs", "Anton",
            "Beier", "Baumann", "Nübel", "ter Stegen", "Goretzka", "Gnabry", "Hummels", "Boateng", "Schweinsteiger", "Lahm",
            "Ballack", "Klose", "Podolski", "Özil", "Mertesacker", "Lehmann", "Kahn", "Klinsmann", "Matthäus", "Völler",
            "Rummenigge", "Breitner", "Beckenbauer", "Maier", "Seeler", "Walter", "Köpke", "Bierhoff", "Sammer", "Effenberg",
            "Möller", "Häßler", "Reuter", "Kohler", "Buchwald", "Vogel", "Friedrich", "Günther", "Schubert", "Franke",
            "Berger", "Winkler", "Roth", "Beck", "Lorenz", "Frank", "Albrecht", "Schuster", "Krauß", "Ludwig",
            "Simon", "Böhm", "Winter", "Krämer", "Vogt", "Stein", "Jäger", "Otto", "Sommer", "Seidel",
            "Heinrich", "Brandt", "Haas", "Schreiber", "Graf", "Schulte", "Dietrich", "Ziegler", "Kuhn", "Pohl",
            "Engel", "Horn", "Busch", "Bergmann", "Voigt"
        };

        #endregion

        #region France Pools (125 First, 55 Middle, 125 Last)

        private static readonly string[] FranceFirstNames =
        {
            "Kylian", "Antoine", "Aurélien", "Eduardo", "Dayot", "William", "Jules", "Théo", "Mike", "Ousmane",
            "Randal", "Marcus", "Bradley", "Youssouf", "Ferland", "Ibrahima", "Benjamin", "Alphonse", "Brice", "Kingsley",
            "Adrien", "N'Golo", "Paul", "Olivier", "Karim", "Hugo", "Raphaël", "Blaise", "Samuel", "Lucas",
            "Zinédine", "Thierry", "Michel", "Patrick", "Marcel", "Didier", "David", "Robert", "Claude", "Lilian",
            "Fabien", "Youri", "Laurent", "Emmanuel", "Sylvain", "Bixente", "Nicolas", "Eric", "Franck", "Samir",
            "Mathieu", "Hatem", "Jérémy", "Loïc", "Florent", "Grégory", "Steve", "Rio", "Bacary", "Gaël",
            "Mamadou", "Aly", "Eliaquim", "Clément", "Morgan", "Corentin", "Tanguy", "Houssem", "Maxence", "Rayan",
            "Warren", "Castello", "Malo", "Leny", "Désiré", "Mathys", "Elye", "Jean-Philippe", "Michael", "Maghnes",
            "Alexandre", "Maxime", "Pierre", "Thomas", "Julien", "Romain", "Sébastien", "Guillaume", "Vincent", "Florian",
            "Quentin", "Valentin", "Alexis", "Nathan", "Enzo", "Gabriel", "Louis", "Arthur", "Léo", "Mathis",
            "Maël", "Nolan", "Timéo", "Christophe", "Bruno", "Bernard", "Alain", "Jean-Pierre", "Dominique", "Guy",
            "Christian", "Henri", "Raymond", "Gérard", "Jacques", "François", "Stéphane", "Frédéric", "Pascal", "Thierry",
            "Patrice", "Hervé", "Gilles", "Serge", "Joël"
        };

        private static readonly string[] FranceMiddleNames =
        {
            "Jean", "Pierre", "Michel", "Philippe", "Alain", "Bernard", "Jacques", "François", "Christian", "Daniel",
            "Gérard", "Claude", "André", "Henri", "Marcel", "Louis", "René", "Paul", "Yves", "Maurice",
            "Joseph", "Roger", "Guy", "Georges", "Robert", "Charles", "Denis", "Raymond", "Marc", "Antoine",
            "Laurent", "Christophe", "Stéphane", "David", "Olivier", "Eric", "Frédéric", "Pascal", "Bruno", "Thierry",
            "Patrice", "Hervé", "Didier", "Vincent", "Gilles", "Serge", "Joël", "Dominique", "Francis", "Xavier",
            "Alexandre", "Maxime", "Sébastien", "Julien", "Romain"
        };

        private static readonly string[] FranceLastNames =
        {
            "Martin", "Bernard", "Thomas", "Petit", "Robert", "Richard", "Durand", "Dubois", "Moreau", "Laurent",
            "Simon", "Michel", "Lefebvre", "Leroy", "Roux", "David", "Bertrand", "Morel", "Fournier", "Girard",
            "Bonnet", "Dupont", "Lambert", "Fontaine", "Rousseau", "Vincent", "Muller", "Lefevre", "Faure", "Andre",
            "Mbappé", "Griezmann", "Tchouaméni", "Camavinga", "Upamecano", "Saliba", "Koundé", "Hernandez", "Maignan", "Dembélé",
            "Kolo Muani", "Thuram", "Barcola", "Fofana", "Mendy", "Konaté", "Pavard", "Samba", "Areola", "Coman",
            "Rabiot", "Kanté", "Pogba", "Giroud", "Benzema", "Lloris", "Varane", "Matuidi", "Umtiti", "Zidane",
            "Henry", "Platini", "Vieira", "Desailly", "Deschamps", "Trezeguet", "Pires", "Makelele", "Barthez", "Blanc",
            "Wiltord", "Dugarry", "Lizarazu", "Anelka", "Cantona", "Ribery", "Nasri", "Ben Arfa", "Valbuena", "Evra",
            "Sagna", "Clichy", "Abidal", "Malouda", "Gourcuff", "Cabaye", "Gameiro", "Payet", "Mercier", "Guerin",
            "Boyer", "Garnier", "Chevalier", "Francois", "Legrand", "Gauthier", "Garcia", "Perrin", "Robin", "Clement",
            "Morin", "Nicolas", "Roussel", "Mathieu", "Gautier", "Masson", "Marchand", "Duhamel", "Roche", "Rey",
            "Colin", "Vidal", "Caron", "Picart", "Aubert", "Renaud", "Dumas", "Lecomte", "Lemoine", "Carpentier",
            "Barbier", "Blanchard", "Brunet", "Rolland", "Benoit"
        };

        #endregion

        #region Italy Pools (125 First, 55 Middle, 125 Last)

        private static readonly string[] ItalyFirstNames =
        {
            "Nicolò", "Federico", "Alessandro", "Gianluigi", "Lorenzo", "Jorginho", "Marco", "Ciro", "Leonardo", "Giorgio",
            "Davide", "Manuel", "Bryan", "Giacomo", "Mateo", "Gianluca", "Riccardo", "Raoul", "Michael", "Stephan",
            "Andrea", "Francesco", "Roberto", "Paolo", "Fabio", "Filippo", "Christian", "Gennaro", "Dino", "Franco",
            "Giuseppe", "Salvatore", "Claudio", "Bruno", "Gaetano", "Antonio", "Demetrio", "Pierluigi", "Angelo", "Mauro",
            "Giancarlo", "Pietro", "Fulvio", "Romeo", "Tarcisio", "Sandro", "Gianni", "Matteo", "Luca", "Simone",
            "Gabriele", "Mattia", "Tommaso", "Edoardo", "Alessio", "Samuele", "Diego", "Giovanni", "Jacopo", "Valerio",
            "Daniele", "Niccolò", "Stefano", "Vincenzo", "Michele", "Domenico", "Massimo", "Fabrizio", "Cristiano", "Alberto",
            "Carlo", "Enrico", "Emanuele", "Dario", "Guido", "Emilio", "Sergio", "Mario", "Luciano", "Cesare",
            "Marcello", "Umberto", "Adriano", "Renato", "Aldo", "Vittorio", "Elio", "Enzo", "Gino", "Destiny",
            "Wilfried", "Moise", "Caleb", "Sebastiano", "Pio", "Massimiliano", "Maurizio", "Attilio", "Guglielmo", "Costantino",
            "Ferdinando", "Ignazio", "Raffaele", "Eugenio", "Silvio", "Carmine", "Rosario", "Pasquale", "Donato", "Cosimo",
            "Biagio", "Felice", "Lucio", "Amedeo", "Ezio", "Fausto", "Ivano", "Manuele", "Flavio", "Massimo",
            "Walter", "Sergio", "Vito", "Ugo", "Tiziano"
        };

        private static readonly string[] ItalyMiddleNames =
        {
            "Maria", "Giovanni", "Antonio", "Francesco", "Giuseppe", "Luigi", "Mario", "Salvatore", "Vincenzo", "Roberto",
            "Pietro", "Domenico", "Carlo", "Michele", "Giorgio", "Angelo", "Franco", "Paolo", "Sergio", "Luciano",
            "Alberto", "Bruno", "Claudio", "Enrico", "Fabrizio", "Giancarlo", "Guido", "Lorenzo", "Massimo", "Marcello",
            "Renato", "Riccardo", "Sandro", "Stefano", "Umberto", "Valerio", "Vittorio", "Cesare", "Dario", "Emilio",
            "Filippo", "Giacomo", "Mauro", "Nicola", "Pierluigi", "Raffaele", "Tommaso", "Aldo", "Edoardo", "Fabio",
            "Pasquale", "Carmine", "Rosario", "Donato", "Cosimo"
        };

        private static readonly string[] ItalyLastNames =
        {
            "Rossi", "Russo", "Ferrari", "Esposito", "Bianchi", "Romano", "Colombo", "Ricci", "Marino", "Greco",
            "Bruno", "Gallo", "Conti", "De Luca", "Mancini", "Costa", "Giordano", "Rizzo", "Lombardi", "Moretti",
            "Barbieri", "Fontana", "Santoro", "Mariani", "Rinaldi", "Caruso", "Ferrara", "Galli", "Martini", "Leone",
            "Barella", "Chiesa", "Bastoni", "Donnarumma", "Pellegrini", "Dimarco", "Frattesi", "Scamacca", "Retegui", "Raspadori",
            "Buongiorno", "Calafiori", "Bellanova", "Cambiaso", "Folorunsho", "Fagioli", "Zaccagni", "El Shaarawy", "Darmian", "Vicario",
            "Meret", "Bonucci", "Chiellini", "Verratti", "Insigne", "Immobile", "Spinazzola", "Locatelli", "Acerbi", "Buffon",
            "Pirlo", "Totti", "Del Piero", "Cannavaro", "Nesta", "Maldini", "Gattuso", "Inzaghi", "Zambrotta", "De Rossi",
            "Camoranesi", "Perrotta", "Toni", "Gilardino", "Materazzi", "Grosso", "Oddo", "Barzagli", "Zaccardo", "Baggio",
            "Baresi", "Zoff", "Riva", "Mazzola", "Rivera", "Scirea", "Cabrini", "Gentile", "Tardelli", "Antognoni",
            "Graziani", "Bergomi", "Collovati", "Oriali", "Marini", "Longo", "Gatti", "Serra", "Ruggiero", "Coppola",
            "Palumbo", "D'Angelo", "De Angelis", "Vitale", "Parisi", "Sorrentino", "Farina", "Basile", "Monti", "Villa",
            "Carbone", "Silvestri", "Grasso", "Marra", "Castelli", "De Rosa", "Pellegrino", "Ferri", "Fabbri", "Sartori",
            "Barone", "Guerra", "Amato", "Silvano", "Testa"
        };

        #endregion

        public static IReadOnlyList<string> GetFirstNames(EuropeanRegion region) => region switch
        {
            EuropeanRegion.UnitedKingdom => UkFirstNames,
            EuropeanRegion.Spain => SpainFirstNames,
            EuropeanRegion.Germany => GermanyFirstNames,
            EuropeanRegion.France => FranceFirstNames,
            EuropeanRegion.Italy => ItalyFirstNames,
            _ => UkFirstNames
        };

        public static IReadOnlyList<string> GetMiddleNames(EuropeanRegion region) => region switch
        {
            EuropeanRegion.UnitedKingdom => UkMiddleNames,
            EuropeanRegion.Spain => SpainMiddleNames,
            EuropeanRegion.Germany => GermanyMiddleNames,
            EuropeanRegion.France => FranceMiddleNames,
            EuropeanRegion.Italy => ItalyMiddleNames,
            _ => UkMiddleNames
        };

        public static IReadOnlyList<string> GetLastNames(EuropeanRegion region) => region switch
        {
            EuropeanRegion.UnitedKingdom => UkLastNames,
            EuropeanRegion.Spain => SpainLastNames,
            EuropeanRegion.Germany => GermanyLastNames,
            EuropeanRegion.France => FranceLastNames,
            EuropeanRegion.Italy => ItalyLastNames,
            _ => UkLastNames
        };

        public static PlayerIdentity GenerateIdentity(EuropeanRegion region, Random? rng = null, ISet<string>? existingNames = null)
        {
            var random = rng ?? new Random();
            var firstPool = GetFirstNames(region);
            var middlePool = GetMiddleNames(region);
            var lastPool = GetLastNames(region);

            for (int attempt = 0; attempt < 50; attempt++)
            {
                string first = firstPool[random.Next(firstPool.Count)];
                string last = lastPool[random.Next(lastPool.Count)];
                string? middle = (random.NextDouble() < 0.25) ? middlePool[random.Next(middlePool.Count)] : null;
                string fullName = $"{first} {last}";

                if (existingNames == null || !existingNames.Contains(fullName))
                {
                    string initial = string.IsNullOrEmpty(first) ? "" : $"{first[0]}. ";
                    return new PlayerIdentity
                    {
                        FirstName = first,
                        MiddleName = middle,
                        LastName = last,
                        FullName = fullName,
                        DisplayName = $"{initial}{last}",
                        Region = region
                    };
                }
            }

            // Fallback if collision limit reached
            string fallbackFirst = firstPool[random.Next(firstPool.Count)];
            string fallbackLast = lastPool[random.Next(lastPool.Count)];
            string fallbackMiddle = middlePool[random.Next(middlePool.Count)];
            string compositeName = $"{fallbackFirst} {fallbackMiddle} {fallbackLast}";
            string fallbackInitial = string.IsNullOrEmpty(fallbackFirst) ? "" : $"{fallbackFirst[0]}. ";

            return new PlayerIdentity
            {
                FirstName = fallbackFirst,
                MiddleName = fallbackMiddle,
                LastName = fallbackLast,
                FullName = compositeName,
                DisplayName = $"{fallbackInitial}{fallbackLast}",
                Region = region
            };
        }

        public static string GeneratePlayerName(EuropeanRegion region, Random? rng = null, ISet<string>? existingNames = null)
        {
            var identity = GenerateIdentity(region, rng, existingNames);
            return identity.FullName;
        }

        public static string GeneratePlayerName(EuropeanRegion region, PlayerRole role, Random? rng = null, ISet<string>? existingNames = null)
        {
            return GeneratePlayerName(region, rng, existingNames);
        }

        public static string GeneratePlayerName(Region region, PlayerRole role, Random? rng = null)
        {
            return GeneratePlayerName((EuropeanRegion)region, rng, null);
        }

        public static string GeneratePlayerName(Region region, PlayerPosition position, Random? rng = null)
        {
            return GeneratePlayerName((EuropeanRegion)region, rng, null);
        }

        public static string GeneratePlayerName(EuropeanRegion region, PlayerPosition position, Random? rng = null)
        {
            return GeneratePlayerName(region, rng, null);
        }

        public static string GeneratePlayerName(Region region, Random? rng = null)
        {
            return GeneratePlayerName((EuropeanRegion)region, rng, null);
        }

        public static string GeneratePlayerName(Random? rng = null)
        {
            var random = rng ?? new Random();
            var region = (EuropeanRegion)random.Next(5);
            return GeneratePlayerName(region, random, null);
        }

        public static EuropeanRegion DetectRegion(string? teamName, string? shortName)
        {
            string search = $"{teamName ?? ""} {shortName ?? ""}".ToUpperInvariant();

            if (search.Contains("ESP") || search.Contains("SPAIN") || search.Contains("MADRID") ||
                search.Contains("BARCELONA") || search.Contains("SEVILLA") || search.Contains("VALENCIA") ||
                search.Contains("IBERIA") || search.Contains("TIK") || search.Contains("TIKI") ||
                search.Contains("FLU") || search.Contains("FLUID"))
            {
                return EuropeanRegion.Spain;
            }

            if (search.Contains(" ITA") || search.StartsWith("ITA ") || search == "ITA" ||
                string.Equals(shortName?.Trim(), "ITA", StringComparison.OrdinalIgnoreCase) ||
                search.Contains("ITALY") || search.Contains("MILAN") ||
                search.Contains("ROMA") || search.Contains("TURIN") || search.Contains("NAPOLI") ||
                search.Contains("CATENACCIO") || search.Contains("CAT") || search.Contains("JUVENTUS") ||
                search.Contains("INTER"))
            {
                return EuropeanRegion.Italy;
            }

            if (search.Contains("GER") || search.Contains("GERMANY") || search.Contains("DEUTSCHLAND") ||
                search.Contains("BLITZ") || search.Contains("CTR") || search.Contains("BAYERN") ||
                search.Contains("BORUSSIA") || search.Contains("MUNICH") || search.Contains("BERLIN"))
            {
                return EuropeanRegion.Germany;
            }

            if (search.Contains("FRA") || search.Contains("FRANCE") || search.Contains("BLEUS") ||
                search.Contains("PARIS") || search.Contains("LYON") || search.Contains("MARSEILLE") ||
                search.Contains("MONACO") || search.Contains("LILLE"))
            {
                return EuropeanRegion.France;
            }

            // Default to United Kingdom (England, Scotland, Wales)
            return EuropeanRegion.UnitedKingdom;
        }
    }
}
