import { useState } from 'react';
import { mcpService } from './services/McpService';

interface Book {
  title: string;
  author: string;
  firstPublishYear?: string;
  coverUrl?: string;
  explanation?: string;
}

function App() {
  const [query, setQuery] = useState('');
  const [books, setBooks] = useState<Book[]>([]);
  const [loading, setLoading] = useState(false);
  const [progress, setProgress] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [hasSearched, setHasSearched] = useState(false);

  const handleSearch = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!query) return;

    setLoading(true);
    setError(null);
    setHasSearched(true);
    setProgress('Connecting to library service...');
    setBooks([]);
    
    try {
      const results = await mcpService.searchLibrary(query, (msg) => {
        setProgress(msg);
      });
      setBooks(results);
    } catch (err) {
      console.error("Search failed", err);
      setError('Search failed. Please check your connection or try again later.');
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="min-h-screen bg-slate-50 font-sans text-slate-900">
      {/* Hero Section */}
      <div className="bg-gradient-to-br from-indigo-600 to-violet-700 py-16 px-4 shadow-lg">
        <div className="max-w-4xl mx-auto text-center">
          <h1 className="text-5xl font-black text-white tracking-tight mb-4 drop-shadow-md">
            Find That Book
          </h1>
          <p className="text-indigo-100 text-lg font-medium max-w-2xl mx-auto">
            Stuck with a half-remembered title? Just type what you know. 
            Our AI librarian will handle the messy details.
          </p>
        </div>
      </div>

      <div className="max-w-6xl mx-auto -mt-10 px-4 pb-20">
        {/* Search Bar */}
        <div className="bg-white rounded-2xl shadow-xl p-2 mb-12 border border-slate-100">
          <form onSubmit={handleSearch} className="flex flex-col sm:flex-row gap-2">
            <input
              type="text"
              value={query}
              onChange={(e) => setQuery(e.target.value)}
              placeholder="e.g., 'that horror book where the hotel is haunted by king'"
              className="flex-1 px-6 py-4 rounded-xl border-none text-lg focus:ring-2 focus:ring-indigo-500 bg-transparent placeholder-slate-400"
            />
            <button
              type="submit"
              disabled={loading}
              className="bg-indigo-600 hover:bg-indigo-500 text-white font-bold py-4 px-10 rounded-xl transition-all active:scale-95 shadow-md hover:shadow-indigo-200 disabled:opacity-50 disabled:active:scale-100 flex items-center justify-center min-w-[140px]"
            >
              {loading ? (
                <div className="flex items-center gap-2">
                  <div className="w-5 h-5 border-2 border-white/30 border-t-white rounded-full animate-spin"></div>
                  <span>Searching</span>
                </div>
              ) : (
                'Find it!'
              )}
            </button>
          </form>
          {loading && (
            <div className="px-6 py-2 text-sm text-indigo-600 font-medium animate-pulse flex items-center gap-2">
              <span className="relative flex h-2 w-2">
                <span className="animate-ping absolute inline-flex h-full w-full rounded-full bg-indigo-400 opacity-75"></span>
                <span className="relative inline-flex rounded-full h-2 w-2 bg-indigo-500"></span>
              </span>
              {progress}
            </div>
          )}
          {error && (
            <div className="px-6 py-3 mt-2 text-sm text-red-600 bg-red-50 rounded-xl font-medium flex items-center gap-2 border border-red-100">
              <svg className="w-5 h-5 text-red-500" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M12 8v4m0 4h.01M21 12a9 9 0 11-18 0 9 9 0 0118 0z" />
              </svg>
              {error}
            </div>
          )}
        </div>

        {/* Results Grid */}
        {books.length > 0 ? (
          <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-8">
            {books.map((book, idx) => (
              <div 
                key={idx} 
                className="group bg-white rounded-2xl shadow-sm hover:shadow-xl transition-all duration-300 border border-slate-100 flex flex-col overflow-hidden"
              >
                <div className="relative h-72 bg-slate-100 overflow-hidden">
                  {book.coverUrl ? (
                    <img 
                      src={book.coverUrl} 
                      alt={book.title} 
                      className="w-full h-full object-contain p-6 group-hover:scale-105 transition-transform duration-500" 
                    />
                  ) : (
                    <div className="w-full h-full flex flex-col items-center justify-center text-slate-300">
                      <svg className="w-16 h-16 mb-2" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                        <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="1.5" d="M12 6.253v13m0-13C10.832 5.477 9.246 5 7.5 5S4.168 5.477 3 6.253v13C4.168 18.477 5.754 18 7.5 18s3.332.477 4.5 1.253m0-13C13.168 5.477 14.754 5 16.5 5c1.747 0 3.332.477 4.5 1.253v13C19.832 18.477 18.247 18 16.5 18c-1.746 0-3.332.477-4.5 1.253" />
                      </svg>
                      <span className="text-sm font-medium">No cover available</span>
                    </div>
                  )}
                  <div className="absolute top-4 right-4 bg-white/90 backdrop-blur px-3 py-1 rounded-full text-xs font-bold text-indigo-600 shadow-sm">
                    {book.firstPublishYear || 'N/A'}
                  </div>
                </div>
                
                <div className="p-6 flex-1 flex flex-col">
                  <h3 className="text-xl font-bold text-slate-800 leading-tight mb-1 group-hover:text-indigo-600 transition-colors">
                    {book.title}
                  </h3>
                  <p className="text-slate-500 font-medium mb-4">
                    by <span className="text-slate-700">{book.author}</span>
                  </p>
                  
                  {book.explanation && (
                    <div className="mt-auto bg-slate-50 p-4 rounded-xl border border-slate-100 relative">
                      <svg className="absolute -top-2 -left-1 w-6 h-6 text-indigo-200" fill="currentColor" viewBox="0 0 24 24">
                        <path d="M14.017 21L14.017 18C14.017 16.8954 14.9124 16 16.017 16H19.017C20.1216 16 21.017 16.8954 21.017 18V21C21.017 22.1046 20.1216 23 19.017 23H16.017C14.9124 23 14.017 22.1046 14.017 21ZM5.017 21L5.017 18C5.017 16.8954 5.91243 16 7.017 16H10.017C11.1216 16 12.017 16.8954 12.017 18V21C12.017 22.1046 11.1216 23 10.017 23H7.017C5.91243 23 5.017 22.1046 5.017 21ZM12.017 13C12.017 10.2386 9.77843 8 7.017 8C4.25557 8 2.017 10.2386 2.017 13H5.017C5.017 11.8954 5.91243 11 7.017 11C8.12157 11 9.017 11.8954 9.017 13H12.017ZM21.017 13C21.017 10.2386 18.7784 8 16.017 8C13.2556 8 11.017 10.2386 11.017 13H14.017C14.017 11.8954 14.9124 11 16.017 11C17.1216 11 18.017 11.8954 18.017 13H21.017Z" />
                      </svg>
                      <p className="text-sm text-slate-600 italic leading-relaxed relative z-10">
                        {book.explanation}
                      </p>
                    </div>
                  )}
                </div>
              </div>
            ))}
          </div>
        ) : (
          !loading && hasSearched && !error && (
            <div className="text-center py-20 bg-white rounded-3xl shadow-sm border border-dashed border-slate-200">
              <div className="text-slate-300 mb-4 flex justify-center">
                <svg className="w-20 h-20" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                  <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="1" d="M9.172 9.172a4 4 0 015.656 0M9 10h.01M15 10h.01M21 12a9 9 0 11-18 0 9 9 0 0118 0z" />
                </svg>
              </div>
              <h3 className="text-xl font-bold text-slate-800">No books found</h3>
              <p className="text-slate-500">Maybe try being a bit more specific or checking the spelling?</p>
            </div>
          )
        )}
      </div>
    </div>
  );
}

export default App;
