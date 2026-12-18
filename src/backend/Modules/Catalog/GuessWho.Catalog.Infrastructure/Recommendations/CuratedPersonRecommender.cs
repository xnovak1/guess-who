using GuessWho.Catalog.Application.Abstractions;
using GuessWho.SharedKernel;

namespace GuessWho.Catalog.Infrastructure.Recommendations;

/// <summary>
/// Stand-in without a model, for tests and running without an API key: recommends people from a built-in list of
/// 160 famous people across many fields, in a random order.
/// </summary>
internal sealed class CuratedPersonRecommender : IPersonRecommender
{
    internal static readonly IReadOnlyList<PersonCandidate> People =
    [
        // Science
        new("Albert Einstein", "Albert Einstein"),
        new("Marie Curie", "Marie Curie"),
        new("Isaac Newton", "Isaac Newton"),
        new("Charles Darwin", "Charles Darwin"),
        new("Galileo Galilei", "Galileo Galilei"),
        new("Nikola Tesla", "Nikola Tesla"),
        new("Stephen Hawking", "Stephen Hawking"),
        new("Rosalind Franklin", "Rosalind Franklin"),
        new("Louis Pasteur", "Louis Pasteur"),
        new("Alexander Fleming", "Alexander Fleming"),
        new("Ada Lovelace", "Ada Lovelace"),
        new("Alan Turing", "Alan Turing"),
        new("Gregor Mendel", "Gregor Mendel"),
        new("Niels Bohr", "Niels Bohr"),
        new("Richard Feynman", "Richard Feynman"),
        new("Jane Goodall", "Jane Goodall"),
        new("Florence Nightingale", "Florence Nightingale"),
        new("Sigmund Freud", "Sigmund Freud"),
        new("Dmitri Mendeleev", "Dmitri Mendeleev"),
        new("Carl Sagan", "Carl Sagan"),
        // Inventors and business
        new("Thomas Edison", "Thomas Edison"),
        new("Steve Jobs", "Steve Jobs"),
        new("Bill Gates", "Bill Gates"),
        new("Elon Musk", "Elon Musk"),
        new("Henry Ford", "Henry Ford"),
        new("Alexander Graham Bell", "Alexander Graham Bell"),
        new("Walt Disney", "Walt Disney"),
        new("Coco Chanel", "Coco Chanel"),
        new("Jeff Bezos", "Jeff Bezos"),
        new("Oprah Winfrey", "Oprah Winfrey"),
        new("Mark Zuckerberg", "Mark Zuckerberg"),
        new("Warren Buffett", "Warren Buffett"),
        // Music
        new("Wolfgang Amadeus Mozart", "Wolfgang Amadeus Mozart"),
        new("Ludwig van Beethoven", "Ludwig van Beethoven"),
        new("Johann Sebastian Bach", "Johann Sebastian Bach"),
        new("Elvis Presley", "Elvis Presley"),
        new("Michael Jackson", "Michael Jackson"),
        new("Freddie Mercury", "Freddie Mercury"),
        new("John Lennon", "John Lennon"),
        new("Madonna", "Madonna"),
        new("Bob Marley", "Bob Marley"),
        new("Beyoncé", "Beyoncé"),
        new("Taylor Swift", "Taylor Swift"),
        new("Frank Sinatra", "Frank Sinatra"),
        new("Aretha Franklin", "Aretha Franklin"),
        new("David Bowie", "David Bowie"),
        new("Louis Armstrong", "Louis Armstrong"),
        new("Antonín Dvořák", "Antonín Dvořák"),
        new("Frédéric Chopin", "Frédéric Chopin"),
        new("Shakira", "Shakira"),
        new("Elton John", "Elton John"),
        new("Whitney Houston", "Whitney Houston"),
        // Film and television
        new("Charlie Chaplin", "Charlie Chaplin"),
        new("Marilyn Monroe", "Marilyn Monroe"),
        new("Audrey Hepburn", "Audrey Hepburn"),
        new("Alfred Hitchcock", "Alfred Hitchcock"),
        new("Steven Spielberg", "Steven Spielberg"),
        new("Meryl Streep", "Meryl Streep"),
        new("Tom Hanks", "Tom Hanks"),
        new("Leonardo DiCaprio", "Leonardo DiCaprio"),
        new("Bruce Lee", "Bruce Lee"),
        new("Jackie Chan", "Jackie Chan"),
        new("Marlon Brando", "Marlon Brando"),
        new("Grace Kelly", "Grace Kelly"),
        new("Stanley Kubrick", "Stanley Kubrick"),
        new("Akira Kurosawa", "Akira Kurosawa"),
        new("Robin Williams", "Robin Williams"),
        new("Morgan Freeman", "Morgan Freeman"),
        // Sport
        new("Muhammad Ali", "Muhammad Ali"),
        new("Pelé", "Pelé"),
        new("Diego Maradona", "Diego Maradona"),
        new("Lionel Messi", "Lionel Messi"),
        new("Cristiano Ronaldo", "Cristiano Ronaldo"),
        new("Michael Jordan", "Michael Jordan"),
        new("Serena Williams", "Serena Williams"),
        new("Usain Bolt", "Usain Bolt"),
        new("Roger Federer", "Roger Federer"),
        new("Michael Phelps", "Michael Phelps"),
        new("Jaromír Jágr", "Jaromír Jágr"),
        new("Martina Navratilova", "Martina Navratilova"),
        new("Emil Zátopek", "Emil Zátopek"),
        new("Wayne Gretzky", "Wayne Gretzky"),
        new("Simone Biles", "Simone Biles"),
        new("Tiger Woods", "Tiger Woods"),
        new("Ayrton Senna", "Ayrton Senna"),
        new("Nadia Comăneci", "Nadia Comăneci"),
        // Literature
        new("William Shakespeare", "William Shakespeare"),
        new("Jane Austen", "Jane Austen"),
        new("Charles Dickens", "Charles Dickens"),
        new("Mark Twain", "Mark Twain"),
        new("Leo Tolstoy", "Leo Tolstoy"),
        new("Fyodor Dostoevsky", "Fyodor Dostoevsky"),
        new("Ernest Hemingway", "Ernest Hemingway"),
        new("Franz Kafka", "Franz Kafka"),
        new("J. K. Rowling", "J. K. Rowling"),
        new("Agatha Christie", "Agatha Christie"),
        new("Gabriel García Márquez", "Gabriel García Márquez"),
        new("Victor Hugo", "Victor Hugo"),
        new("Oscar Wilde", "Oscar Wilde"),
        new("Virginia Woolf", "Virginia Woolf"),
        new("Homer", "Homer"),
        new("Dante Alighieri", "Dante Alighieri"),
        new("Miguel de Cervantes", "Miguel de Cervantes"),
        new("Karel Čapek", "Karel Čapek"),
        new("Václav Havel", "Václav Havel"),
        new("Maya Angelou", "Maya Angelou"),
        // Visual arts
        new("Leonardo da Vinci", "Leonardo da Vinci"),
        new("Michelangelo", "Michelangelo"),
        new("Vincent van Gogh", "Vincent van Gogh"),
        new("Pablo Picasso", "Pablo Picasso"),
        new("Frida Kahlo", "Frida Kahlo"),
        new("Claude Monet", "Claude Monet"),
        new("Salvador Dalí", "Salvador Dalí"),
        new("Rembrandt", "Rembrandt"),
        new("Andy Warhol", "Andy Warhol"),
        new("Alfons Mucha", "Alphonse Mucha"),
        new("Banksy", "Banksy"),
        new("Gustav Klimt", "Gustav Klimt"),
        // Philosophy and religion
        new("Socrates", "Socrates"),
        new("Plato", "Plato"),
        new("Aristotle", "Aristotle"),
        new("Confucius", "Confucius"),
        new("Gautama Buddha", "The Buddha"),
        new("Mother Teresa", "Mother Teresa"),
        new("Martin Luther", "Martin Luther"),
        new("Karl Marx", "Karl Marx"),
        new("Friedrich Nietzsche", "Friedrich Nietzsche"),
        new("Pope John Paul II", "Pope John Paul II"),
        new("Dalai Lama", "14th Dalai Lama"),
        // Exploration
        new("Christopher Columbus", "Christopher Columbus"),
        new("Neil Armstrong", "Neil Armstrong"),
        new("Yuri Gagarin", "Yuri Gagarin"),
        new("Marco Polo", "Marco Polo"),
        new("Ferdinand Magellan", "Ferdinand Magellan"),
        new("Amelia Earhart", "Amelia Earhart"),
        new("Roald Amundsen", "Roald Amundsen"),
        new("Edmund Hillary", "Edmund Hillary"),
        new("Valentina Tereshkova", "Valentina Tereshkova"),
        new("James Cook", "James Cook"),
        // History and politics
        new("Napoleon", "Napoleon"),
        new("Julius Caesar", "Julius Caesar"),
        new("Cleopatra", "Cleopatra"),
        new("Alexander the Great", "Alexander the Great"),
        new("Genghis Khan", "Genghis Khan"),
        new("Abraham Lincoln", "Abraham Lincoln"),
        new("Winston Churchill", "Winston Churchill"),
        new("Mahatma Gandhi", "Mahatma Gandhi"),
        new("Nelson Mandela", "Nelson Mandela"),
        new("Martin Luther King Jr.", "Martin Luther King Jr."),
        new("Queen Victoria", "Queen Victoria"),
        new("Elizabeth II", "Elizabeth II"),
        new("Joan of Arc", "Joan of Arc"),
        new("George Washington", "George Washington"),
        new("Barack Obama", "Barack Obama"),
        new("Che Guevara", "Che Guevara"),
        new("Charles IV", "Charles IV, Holy Roman Emperor"),
        new("Tomáš Garrigue Masaryk", "Tomáš Garrigue Masaryk"),
        new("Malala Yousafzai", "Malala Yousafzai"),
        new("Catherine the Great", "Catherine the Great"),
        new("Princess Diana", "Diana, Princess of Wales"),
    ];

    public Task<Result<IReadOnlyList<PersonCandidate>>> RecommendAsync(
        int count, IReadOnlyCollection<string> excludedNames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(excludedNames);

        var excluded = new HashSet<string>(excludedNames, StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<PersonCandidate> picked = People
            .Where(p => !excluded.Contains(p.Name))
            .OrderBy(_ => Random.Shared.Next())
            .Take(count)
            .ToList();
        return Task.FromResult(Result.Success(picked));
    }
}
