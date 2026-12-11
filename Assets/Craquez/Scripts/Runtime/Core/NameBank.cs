using System;
using System.Collections.Generic;

namespace Craquez
{
    /// <summary>Nomes de jogadores por região (fictícios, combinados ao acaso). Lógica pura.</summary>
    public static class NameBank
    {
        static readonly Dictionary<string, string[][]> bancos = new Dictionary<string, string[][]>
        {
            { "BR", new[] {
                new[] { "Lucas","Rafael","Thiago","Gabriel","Matheus","Bruno","Diego","Felipe","Caio","Vinícius","Anderson","Rodrigo","Leandro","Henrique","Wesley","Everton","Willian","Jonas","Davi","Murilo" },
                new[] { "Silva","Santos","Oliveira","Souza","Pereira","Costa","Rocha","Almeida","Barbosa","Ribeiro","Carvalho","Gomes","Martins","Araújo","Nascimento","Lopes","Moura","Cardoso","Teixeira","Duarte","Freitas","Monteiro","Camargo","Batista" } } },
            { "PT", new[] {
                new[] { "João","Tiago","Rui","Nuno","Pedro","Diogo","Ricardo","André","Fábio","Hugo","Bernardo","Gonçalo","Rúben","Sérgio","Duarte" },
                new[] { "Ferreira","Carvalho","Pinto","Machado","Sousa","Fonseca","Cunha","Moreira","Matos","Mendes","Correia","Lima","Tavares","Antunes","Barros","Vieira","Pacheco","Ramos" } } },
            { "ES", new[] {
                new[] { "Álvaro","Sergio","Iván","Pablo","Javier","Adrián","Marcos","Raúl","Hugo","Dani","Iker","Mario","Óscar","Víctor","Joaquín" },
                new[] { "García","Fernández","Ruiz","Navarro","Molina","Ortega","Delgado","Castro","Vega","Herrera","Medina","Campos","Iglesias","Prieto","Santana","Reyes","Cabrera","Marín" } } },
            { "AR", new[] {
                new[] { "Matías","Facundo","Nicolás","Lautaro","Franco","Emiliano","Gonzalo","Maximiliano","Ezequiel","Agustín","Federico","Santiago","Tomás" },
                new[] { "Acosta","Benítez","Ledesma","Paz","Quiroga","Sosa","Ponce","Villalba","Giménez","Luna","Arias","Peralta","Domínguez","Funes","Cabral","Ibarra","Robles","Soria" } } },
            { "EN", new[] {
                new[] { "Jack","Harry","Oliver","Charlie","Callum","Mason","Liam","Reece","Connor","Ben","Luke","Jordan","Tyler","Declan","Ryan" },
                new[] { "Walker","Hughes","Carter","Brooks","Palmer","Hayes","Fletcher","Bennett","Wood","Mills","Grant","Booth","Doyle","Pearce","Stone","Hart","Rhodes","Barker" } } },
            { "FR", new[] {
                new[] { "Hugo","Lucas","Théo","Maxime","Antoine","Romain","Baptiste","Kylian","Yanis","Florian","Jules","Mathis","Axel","Nolan","Samir" },
                new[] { "Moreau","Laurent","Girard","Fontaine","Roux","Lambert","Colin","Dupont","Garnier","Besson","Perrin","Marchand","Rey","Bonnet","Chevalier","Mercier","Diallo","Traoré" } } },
            { "DE", new[] {
                new[] { "Jonas","Lukas","Felix","Leon","Niklas","Tim","Moritz","Kai","Jan","Florian","Marvin","Fabian","Timo","Emre","Paul" },
                new[] { "Müller","Schmidt","Keller","Brandt","Hoffmann","Vogel","Krause","Lehmann","Becker","Koch","Richter","Wolf","Neumann","Schäfer","Winter","Engel","Krüger","Sommer" } } },
            { "IT", new[] {
                new[] { "Marco","Luca","Matteo","Federico","Alessio","Davide","Simone","Lorenzo","Andrea","Nicola","Riccardo","Giacomo","Stefano","Emanuele","Fabio" },
                new[] { "Rossi","Ferrari","Esposito","Bianchi","Romano","Colombo","Ricci","Marino","Greco","Bruno","Gallo","Conti","De Luca","Mancini","Costa","Giordano","Rizzo","Lombardi" } } }
        };

        /// <summary>Gera um nome curto sem repetir dentro de <paramref name="usados"/>.</summary>
        public static string Gerar(Random rng, string regiao, HashSet<string> usados)
        {
            string[][] b;
            if (regiao == null || !bancos.TryGetValue(regiao, out b)) b = bancos["BR"];
            for (int i = 0; i < 30; i++)
            {
                string sob = b[1][rng.Next(b[1].Length)];
                string n = rng.NextDouble() < 0.7 ? sob : b[0][rng.Next(b[0].Length)];
                if (usados.Add(n)) return n;
            }
            string f = b[0][rng.Next(b[0].Length)] + " " + b[1][rng.Next(b[1].Length)][0] + ".";
            usados.Add(f);
            return f;
        }
    }
}
