import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import App from './App';
import { describe, it, expect, vi, beforeEach, Mock } from 'vitest';
import { mcpService } from './services/McpService';

// Mock the mcpService
vi.mock('./services/McpService', () => ({
  mcpService: {
    searchLibrary: vi.fn(),
  },
}));

describe('App', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('renders the main UI elements', () => {
    render(<App />);
    expect(screen.getByText('Find That Book')).toBeInTheDocument();
    expect(screen.getByPlaceholderText(/that horror book/i)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /find it!/i })).toBeInTheDocument();
  });

  it('performs a search and displays results', async () => {
    // Setup mock return value
    const mockBooks = [
      {
        title: 'The Shining',
        author: 'Stephen King',
        firstPublishYear: '1977',
        explanation: 'This matches the haunted hotel description.',
      },
    ];
    (mcpService.searchLibrary as Mock).mockResolvedValue(mockBooks);

    render(<App />);

    // Type in the search box
    const input = screen.getByPlaceholderText(/that horror book/i);
    fireEvent.change(input, { target: { value: 'haunted hotel king' } });

    // Submit the form
    const button = screen.getByRole('button', { name: /find it!/i });
    fireEvent.click(button);

    // Ensure loading state changes the button text
    expect(screen.getByRole('button', { name: /searching/i })).toBeInTheDocument();

    // Ensure service was called correctly
    expect(mcpService.searchLibrary).toHaveBeenCalledWith('haunted hotel king', expect.any(Function));

    // Wait for the results to appear
    await waitFor(() => {
      expect(screen.getByText('The Shining')).toBeInTheDocument();
    });

    // Verify book details rendered
    expect(screen.getByText(/Stephen King/)).toBeInTheDocument();
    expect(screen.getByText('1977')).toBeInTheDocument();
    expect(screen.getByText('This matches the haunted hotel description.')).toBeInTheDocument();
  });

  it('displays a no books found message when search yields empty results', async () => {
    (mcpService.searchLibrary as Mock).mockResolvedValue([]);

    render(<App />);

    const input = screen.getByPlaceholderText(/that horror book/i);
    fireEvent.change(input, { target: { value: 'nonexistent book query' } });
    fireEvent.click(screen.getByRole('button', { name: /find it!/i }));

    await waitFor(() => {
      expect(screen.getByText('No books found')).toBeInTheDocument();
    });
  });

  it('displays an error message when the search fails', async () => {
    (mcpService.searchLibrary as Mock).mockRejectedValue(new Error('Network error'));

    render(<App />);

    const input = screen.getByPlaceholderText(/that horror book/i);
    fireEvent.change(input, { target: { value: 'error query' } });
    fireEvent.click(screen.getByRole('button', { name: /find it!/i }));

    await waitFor(() => {
      expect(screen.getByText('Search failed. Please check your connection or try again later.')).toBeInTheDocument();
    });
    
    // Ensure the loading text is gone and the button is back to "Find it!"
    expect(screen.getByRole('button', { name: /find it!/i })).toBeInTheDocument();
  });
});
