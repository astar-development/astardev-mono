namespace AStarDev.WallhavenScraper.Configuration;

/// <summary>
/// The famous people a new scraper starts with: about 100 each of well-known actresses, singers and models. Wallhaven's tag categories cannot tell a
/// well-known person from an unknown one, so famous needs a list of names. The owner edits it in Settings.
/// </summary>
public static class FamousPeopleDefaults
{
    /// <summary>Actresses, then singers (K-pop names as Wallhaven tags them, with the group in brackets), then models.</summary>
    public static IReadOnlyList<string> Names { get; } =
    [
        // Actresses
        "Alexandra Daddario", "Alicia Vikander", "Amanda Seyfried", "Amber Heard", "Amy Adams", "Ana de Armas", "Angelina Jolie", "Anne Hathaway",
        "Anya Taylor-Joy", "Brie Larson", "Cameron Diaz", "Cate Blanchett", "Charlize Theron", "Chloë Grace Moretz", "Chloe Grace Moretz", "Daisy Ridley",
        "Dakota Johnson", "Deepika Padukone", "Elizabeth Olsen", "Elle Fanning", "Emilia Clarke", "Emily Blunt", "Emily Ratajkowski",
        "Emma Roberts", "Emma Stone", "Emma Watson", "Eva Green", "Eva Mendes", "Florence Pugh", "Gal Gadot", "Gemma Arterton", "Halle Berry",
        "Hailee Steinfeld", "Hayley Atwell", "Jennifer Aniston", "Jennifer Connelly", "Jennifer Garner", "Jennifer Lawrence", "Jenna Ortega",
        "Jessica Alba", "Jessica Biel", "Jessica Chastain", "Jodie Comer", "Julia Roberts", "Kaley Cuoco", "Karen Gillan", "Kate Beckinsale",
        "Kate Mara", "Kate Upton", "Kate Winslet", "Katherine Langford", "Keira Knightley", "Kristen Bell", "Kristen Stewart", "Lily Collins",
        "Lily James", "Lucy Liu", "Lupita Nyong'o", "Maisie Williams", "Margot Robbie", "Megan Fox", "Michelle Rodriguez", "Mila Kunis",
        "Millie Bobby Brown", "Monica Bellucci", "Natalie Dormer", "Natalie Portman", "Naomi Scott", "Naomi Watts", "Nicole Kidman", "Nina Dobrev",
        "Olivia Wilde", "Penélope Cruz", "Penelope Cruz", "Priyanka Chopra", "Rachel McAdams", "Rebecca Ferguson", "Rooney Mara", "Rosamund Pike",
        "Rose Byrne", "Saoirse Ronan", "Salma Hayek", "Sandra Bullock", "Scarlett Johansson", "Sophie Turner", "Sydney Sweeney", "Thandiwe Newton",
        "Tessa Thompson", "Uma Thurman", "Vanessa Hudgens", "Victoria Justice", "Zendaya", "Zoe Saldana", "Zoey Deutch", "Elisha Cuthbert",
        "Jennifer Love Hewitt", "Mary Elizabeth Winstead", "Odessa Young", "Sofia Vergara",

        // Singers
        "Adele", "Alicia Keys", "Ariana Grande", "Avril Lavigne", "Beyoncé", "Beyonce", "Billie Eilish", "Britney Spears", "Camila Cabello",
        "Cardi B", "Carly Rae Jepsen", "Celine Dion", "Charli XCX", "Cher", "Christina Aguilera", "Demi Lovato", "Doja Cat", "Ellie Goulding",
        "Gwen Stefani", "Halsey", "Hayley Williams", "Iggy Azalea", "Jennifer Lopez", "Jessie J", "Jessie Ware", "Katy Perry", "Kesha",
        "Kylie Minogue", "Lady Gaga", "Lana Del Rey", "Lizzo", "Lorde", "Madonna", "Mariah Carey", "Miley Cyrus", "Nelly Furtado", "Nicki Minaj",
        "Normani", "Olivia Rodrigo", "Pink", "Rihanna", "Rita Ora", "Sabrina Carpenter", "Selena Gomez", "Shakira", "Sia", "SZA", "Taylor Swift",
        "Tate McRae", "Ava Max", "Bebe Rexha", "Becky G", "Anitta", "Karol G", "Rosalía", "Rosalia", "Grimes", "Amy Lee", "Lindsey Stirling",
        "Zara Larsson", "Dua Lipa", "Raye", "Mabel", "Anne-Marie", "Jess Glynne", "Florence Welch", "Paloma Faith", "Leona Lewis", "Cheryl",
        "Lisa (Blackpink)", "Jennie (Blackpink)", "Jisoo (Blackpink)", "Rosé (Blackpink)", "IU", "Taeyeon (Girls' Generation)", "Yoona (Girls' Generation)",
        "Irene (Red Velvet)", "Seulgi (Red Velvet)", "Wendy (Red Velvet)", "Joy (Red Velvet)", "Yeri (Red Velvet)", "Karina (Aespa)", "Winter (Aespa)",
        "Giselle (Aespa)", "Ningning (Aespa)", "Nayeon (Twice)", "Jihyo (Twice)", "Sana (Twice)", "Momo (Twice)", "Mina (Twice)", "Tzuyu (Twice)",
        "Dahyun (Twice)", "Chaeyoung (Twice)", "Jeongyeon (Twice)", "Yuna (Itzy)", "Ryujin (Itzy)", "Yeji (Itzy)", "Chaeryeong (Itzy)", "Lia (Itzy)",
        "Hanni (NewJeans)", "Haerin (NewJeans)", "Minji (NewJeans)", "Danielle (NewJeans)", "Hyein (NewJeans)", "Jang Wonyoung", "Wonyoung (Ive)",
        "Yujin (Ive)", "Sakura (Le Sserafim)", "Kazuha (Le Sserafim)", "Chaewon (Le Sserafim)", "Yunjin (Le Sserafim)", "Eunchae (Le Sserafim)",
        "Soyeon ((G)I-dle)", "Miyeon ((G)I-dle)", "Yuqi ((G)I-dle)", "Minnie ((G)I-dle)", "Ahyeon (Babymonster)", "Wonhee (Illit)", "Minju (Illit)",
        "Yunah (Illit)", "Tsuki (Billlie)", "Manon Bannerman", "Sophia Laforteza", "Daniela Avanzini", "Megan Skiendiel", "Lara Raj",

        // Models
        "Adriana Lima", "Alessandra Ambrosio", "Barbara Palvin", "Behati Prinsloo", "Bella Hadid", "Candice Swanepoel", "Cara Delevingne",
        "Cindy Crawford", "Claudia Schiffer", "Doutzen Kroes", "Elsa Hosk", "Gigi Hadid", "Gisele Bündchen", "Gisele Bundchen", "Heidi Klum",
        "Irina Shayk", "Isabeli Fontana", "Jasmine Tookes", "Josephine Skriver", "Joan Smalls", "Karlie Kloss", "Kate Moss", "Kendall Jenner",
        "Kylie Jenner", "Kim Kardashian", "Lily Aldridge", "Lily Donaldson", "Lindsey Wixson", "Liu Wen", "Martha Hunt", "Miranda Kerr",
        "Naomi Campbell", "Natasha Poly", "Romee Strijd", "Rosie Huntington-Whiteley", "Sara Sampaio", "Stella Maxwell", "Taylor Hill",
        "Tyra Banks", "Winnie Harlow", "Hailey Bieber", "Hailey Baldwin", "Chrissy Teigen", "Christie Brinkley", "Elle Macpherson", "Eva Herzigová",
        "Eva Herzigova", "Helena Christensen", "Linda Evangelista", "Christy Turlington", "Carla Bruni", "Laetitia Casta", "Natalia Vodianova",
        "Karolína Kurková", "Karolina Kurkova", "Anja Rubik", "Magdalena Frackowiak", "Constance Jablonski", "Frida Gustavsson", "Grace Elizabeth",
        "Devon Windsor", "Lais Ribeiro", "Shanina Shaik", "Sui He", "Ming Xi", "Kelly Gale", "Sabrina Lynn", "Toni Garrn", "Vita Sidorkina",
        "Georgia Fowler", "Cindy Bruna", "Leomie Anderson", "Alexina Graham", "Lorena Rae", "Alanna Arrington", "Myla Dalbesio", "Hannah Ferguson",
        "Nina Agdal", "Kate Bock", "Camille Kostek", "Charlotte McKinney", "Genevieve Morton", "Hannah Davis", "Chanel Iman",
        "Ashley Graham", "Iskra Lawrence", "Robyn Lawley", "Emily DiDonato", "Abbey Lee Kershaw", "Jourdan Dunn", "Edie Campbell", "Adwoa Aboah",
        "Kaia Gerber", "Paloma Elsesser", "Imaan Hammam", "Anok Yai", "Adut Akech", "Vittoria Ceretti", "Mona Tougaard", "Rianne van Rompaey",
        "Sasha Luss", "Valentina Sampaio", "Gizele Oliveira", "Daria Strokous", "Sara Jean Underwood", "Kelly Brook", "Lucy Pinder", "Holly Peers"
    ];
}
